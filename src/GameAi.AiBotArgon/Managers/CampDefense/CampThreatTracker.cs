/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Perception;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>The currently known danger in one camp area.</summary>
/// <param name="GroundPower">The strength of enemies on the ground, including towers and unexplained damage.</param>
/// <param name="AirPower">The strength of observed aircraft.</param>
/// <param name="VisibleEnemies">Enemy units currently observed in or approaching the area.</param>
/// <param name="VisibleStructures">Armed enemy structures currently observed within reach of the camp.</param>
/// <param name="UnseenAttack">A tile to investigate when damage or a remembered tower has no visible source.</param>
internal sealed record CampSectorThreat(int GroundPower, int AirPower,
    IReadOnlyList<AiMobileObservation> VisibleEnemies,
    IReadOnlyList<AiStructureObservation> VisibleStructures,
    Point? UnseenAttack)
{
    /// <summary>Gets the combined strength of the threat.</summary>
    internal int Power => GroundPower + AirPower;

    /// <summary>Gets whether defenders can currently see at least one target in the area.</summary>
    internal bool HasVisibleTargets => VisibleEnemies.Count > 0 || VisibleStructures.Count > 0;
}

/// <summary>Assigns enemies and damage to camp areas and remembers recent attacks.</summary>
/// <remarks>
/// The areas are the camp approaches and the inner camp around the headquarters. An enemy belongs
/// to the area whose center it reaches most cheaply, so an intruder that passed an approach is
/// handed to the inner camp. Enemies further out count only while they approach the camp, which
/// gives the defense time to move before they arrive.
/// </remarks>
internal sealed class CampThreatTracker
{
    /// <summary>The identifier of the inner camp area, shared with the reserve sector.</summary>
    internal const int InnerAreaId = -1;

    /// <summary>The distance from the headquarters within which enemies and damage concern the camp.</summary>
    internal const int CampRadiusInTiles = 40;

    private const int EarlyWarningRadiusInTiles = 60;
    private const int ApproachRadiusInTiles = 30;

    /// <summary>The distance from an area center within which an enemy counts even while it waits.</summary>
    /// <remarks>
    /// A few tiles beyond the defenders' leash, so a siege in front of an approach counts, while the units of a
    /// nearby enemy camp, more than 20 tiles out on MLTI_02, count only once they move toward the camp.
    /// </remarks>
    private const int WaitingThreatRadiusInTiles = 16;
    private const int ReachMarginInTiles = 3;
    private const int InvestigationReachInTiles = 6;
    private const int QuietTicks = 6 * GameRules.TicksPerSecond;
    private const int RouteSearchBudget = 768;
    private const int AreaReuseTicks = 2 * GameRules.TicksPerSecond;

    private const int ApproachCostBudget = EarlyWarningRadiusInTiles * 20;

    private readonly Dictionary<int, (int Tick, int Ground, int Air, Point? UnseenAttack)> _recent = [];
    private readonly Dictionary<Guid, (Point Position, int Tick)> _lastVisiblePositions = [];
    private readonly Dictionary<Guid, (Point Tile, int? AreaId, int Tick)> _enemyAreas = [];
    private readonly Dictionary<Point, AiPathCostMap> _centerCosts = [];

    /// <summary>The routes of enemies to the camp areas, kept while the known obstacles stay the same.</summary>
    private readonly RouteCostCache _routes = new();

    /// <summary>Updates threat estimates using only current and previously observed facts.</summary>
    /// <param name="context">The current decision and the previous observation.</param>
    /// <param name="approachCenters">Centers of camp approaches, excluding the inner camp.</param>
    /// <param name="campAnchor">The chosen headquarters tile.</param>
    /// <param name="campAccess">A currently clear post near the headquarters, the center of the inner camp.</param>
    /// <param name="referencePower">The strength of an average defender, used for damage without a visible source.</param>
    /// <param name="referenceDefinitionId">The ground vehicle whose routes assign approaching enemies outside the camp.</param>
    /// <returns>Threats whose current observation or recent damage still warrants a response.</returns>
    internal IReadOnlyDictionary<int, CampSectorThreat> Update(DecisionContext context,
        IReadOnlyDictionary<int, Point> approachCenters, Point campAnchor, Point campAccess, int referencePower,
        int referenceDefinitionId)
    {
        var centers = new Dictionary<int, Point>(approachCenters) { [InnerAreaId] = campAccess };
        var ground = centers.Keys.ToDictionary(id => id, _ => 0);
        var air = centers.Keys.ToDictionary(id => id, _ => 0);
        var damage = centers.Keys.ToDictionary(id => id, _ => 0);
        var enemies = centers.Keys.ToDictionary(id => id, _ => new List<AiMobileObservation>());
        var structures = centers.Keys.ToDictionary(id => id, _ => new List<AiStructureObservation>());
        var unseen = new Dictionary<int, Point>();
        Point[] assets = FindCampAssets(context, campAnchor);

        foreach (AiMobileObservation enemy in context.World.VisibleEnemyUnitObservations)
        {
            if (FindEnemyArea(context, enemy, centers, campAnchor, campAccess, referenceDefinitionId, assets)
                is not int areaId)
            {
                continue;
            }

            enemies[areaId].Add(enemy);
            int power = Math.Max(1, CombatPower.Of(enemy, againstAir: false));
            if (enemy.IsAirborne)
            {
                air[areaId] += power;
            }
            else
            {
                ground[areaId] += power;
            }
        }

        foreach (Guid id in _lastVisiblePositions.Keys.Where(id =>
            context.CurrentTick - _lastVisiblePositions[id].Tick > QuietTicks).ToArray())
        {
            _lastVisiblePositions.Remove(id);
        }

        foreach (Guid id in _enemyAreas.Keys.Where(id =>
            context.CurrentTick - _enemyAreas[id].Tick > AreaReuseTicks).ToArray())
        {
            _enemyAreas.Remove(id);
        }

        foreach (AiStructureObservation structure in context.World.VisibleEnemyStructureObservations)
        {
            Point tile = AiGeometry.GetTile(structure.Position);
            if (!IsTowerThreat(structure.DefinitionId, tile, campAnchor, assets))
            {
                continue;
            }

            int areaId = FindNearestArea(tile, centers);
            structures[areaId].Add(structure);
            ground[areaId] += Math.Max(1, CombatPower.Of(structure, againstAir: false));
        }

        var visibleStructureIds = context.World.VisibleEnemyStructureObservations
            .Select(structure => structure.Id).ToHashSet();
        foreach (RememberedStructure remembered in context.WorldModel.EnemyStructures)
        {
            Point tile = AiGeometry.GetTile(remembered.Position);
            if (visibleStructureIds.Contains(remembered.Id) ||
                !IsTowerThreat(remembered.DefinitionId, tile, campAnchor, assets))
            {
                continue;
            }

            int areaId = FindNearestArea(tile, centers);
            int hitPoints = BuildingDefinitionCatalog.TryGet(remembered.DefinitionId, out BuildingDefinition? building)
                ? building.MaximumHitPoints : 1;
            ground[areaId] += Math.Max(1, CombatPower.Of(
                CombatDefinitionCatalog.Get(remembered.DefinitionId), hitPoints, againstAir: false));
            unseen.TryAdd(areaId, tile);
        }

        AddDamage(context, centers, campAnchor, referencePower, damage, unseen);
        return Remember(context.CurrentTick, centers.Keys, ground, air, damage, enemies, structures, unseen);
    }

    /// <summary>Assigns a visible enemy to a camp area, or rejects it when it cannot threaten the camp.</summary>
    /// <remarks>
    /// An approaching enemy outside the camp radius belongs to the area it reaches most cheaply on the
    /// ground. Inside the camp radius, an enemy far from every area center counts only while it approaches
    /// or while it can fire at an own building or unit, so the waiting units of a nearby enemy camp raise no
    /// threat. An enemy that stays on its tile keeps its area for a moment, which saves route searches
    /// during sieges.
    /// </remarks>
    private int? FindEnemyArea(DecisionContext context, AiMobileObservation enemy,
        IReadOnlyDictionary<int, Point> centers, Point campAnchor, Point campAccess, int referenceDefinitionId,
        IReadOnlyList<Point> assets)
    {
        Point tile = AiGeometry.GetCell(enemy.Position);
        int distance = Distance(tile, campAnchor);
        bool isApproaching = _lastVisiblePositions.TryGetValue(enemy.Id, out var sighting) &&
            sighting.Tick < context.CurrentTick && distance < Distance(sighting.Position, campAnchor);
        if (distance <= EarlyWarningRadiusInTiles)
        {
            _lastVisiblePositions[enemy.Id] = (tile, context.CurrentTick);
        }

        if (distance > CampRadiusInTiles)
        {
            return isApproaching && distance <= EarlyWarningRadiusInTiles
                ? FindApproachingArea(context, enemy, tile, centers, referenceDefinitionId)
                : null;
        }

        if (!isApproaching && !IsNearArea(tile, centers) && !CanReachAsset(enemy, tile, assets))
        {
            return null;
        }

        if (_enemyAreas.TryGetValue(enemy.Id, out var known) && known.Tile == tile)
        {
            return known.AreaId;
        }

        int? areaId = FindReachableArea(context, enemy, tile, centers, campAccess);
        _enemyAreas[enemy.Id] = (tile, areaId, context.CurrentTick);
        return areaId;
    }

    /// <summary>Finds the area whose center an approaching enemy outside the camp reaches most cheaply.</summary>
    /// <remarks>
    /// A route search from every enemy over this distance would exceed its budget, so the costs from
    /// every area center are searched once with a reference ground vehicle and kept while the center
    /// stays. Aircraft and enemies without a ground route belong to the nearest area.
    /// </remarks>
    private int FindApproachingArea(DecisionContext context, AiMobileObservation enemy, Point tile,
        IReadOnlyDictionary<int, Point> centers, int referenceDefinitionId)
    {
        if (enemy.IsAirborne)
        {
            return FindNearestArea(tile, centers);
        }

        int? best = null;
        int bestCost = int.MaxValue;
        foreach ((int areaId, Point center) in centers.OrderBy(center => center.Key))
        {
            if (!_centerCosts.TryGetValue(center, out AiPathCostMap? costs))
            {
                costs = context.World.Spatial.FindPathCosts(referenceDefinitionId, center, ApproachCostBudget);
                _centerCosts.Add(center, costs);
            }

            if (costs.GetCost(tile) is int cost && cost < bestCost)
            {
                best = areaId;
                bestCost = cost;
            }
        }

        return best ?? FindNearestArea(tile, centers);
    }

    /// <summary>Finds the area of an enemy inside the camp radius that can reach the camp or fire at it.</summary>
    private int? FindReachableArea(DecisionContext context, AiMobileObservation enemy, Point tile,
        IReadOnlyDictionary<int, Point> centers, Point campAccess)
    {
        AiPathQueryResult? innerRoute = null;
        if (!enemy.IsAirborne)
        {
            innerRoute = _routes.FindPathCost(context.World.Spatial, enemy.DefinitionId, tile, campAccess,
                RouteSearchBudget);
            if (innerRoute.Value.Status is not (AiSpatialQueryStatus.Reachable or AiSpatialQueryStatus.Unknown) &&
                !CanFireAtCamp(context, enemy, campAccess))
            {
                return null;
            }
        }

        return FindArea(context, enemy, tile, centers, innerRoute) ?? FindNearestArea(tile, centers);
    }

    /// <summary>Adds recent damage that no visible enemy explains to the nearest area.</summary>
    /// <remarks>
    /// Damage within weapon reach of a visible enemy is already answered by fighting that enemy. A
    /// vanished unit counts as damaged only when the world model reports it as lost, so a vehicle
    /// that deployed or a technician that entered a building raises no alarm.
    /// </remarks>
    private static void AddDamage(DecisionContext context, IReadOnlyDictionary<int, Point> centers,
        Point campAnchor, int referencePower, Dictionary<int, int> damage, Dictionary<int, Point> unseen)
    {
        if (context.WorldModel.Previous is not { } previous)
        {
            return;
        }

        (Point Tile, int Reach)[] attackers =
        [
            .. context.World.VisibleEnemyUnitObservations
                .Select(enemy => (AiGeometry.GetCell(enemy.Position), CombatLoadoutResolver.TryResolve(
                    enemy.DefinitionId, enemy.PrototypeConfigurationWord, out CombatDefinition? combat)
                    ? ReachOf(combat) : 0)),
            .. context.World.VisibleEnemyStructureObservations
                .Select(structure => (AiGeometry.GetTile(structure.Position),
                    CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? combat)
                        ? ReachOf(combat) : 0)),
        ];

        Dictionary<Guid, AiMobileObservation> units = context.World.OwnUnitObservations
            .ToDictionary(unit => unit.Id);
        HashSet<Guid> lostUnits = context.Events
            .Where(change => change.Kind == WorldEventKind.OwnUnitLost)
            .Select(change => change.EntityId)
            .ToHashSet();
        foreach (AiMobileObservation unit in previous.OwnUnits)
        {
            bool isDamaged = units.TryGetValue(unit.Id, out AiMobileObservation? current)
                ? current.HitPoints < unit.HitPoints
                : lostUnits.Contains(unit.Id);
            Add(unit.Position, isDamaged);
        }

        Dictionary<Guid, AiStructureObservation> structures = context.World.OwnStructureObservations
            .ToDictionary(structure => structure.Id);
        foreach (AiStructureObservation structure in previous.OwnStructures)
        {
            int currentHealth = structures.TryGetValue(structure.Id, out AiStructureObservation? current)
                ? current.HitPoints : 0;
            Add(structure.Position, currentHealth < structure.HitPoints);
        }

        void Add(FixedVector2 position, bool isDamaged)
        {
            Point tile = AiGeometry.GetTile(position);
            if (!isDamaged || Distance(tile, campAnchor) > CampRadiusInTiles ||
                attackers.Any(attacker => Distance(attacker.Tile, tile) <= attacker.Reach))
            {
                return;
            }

            int areaId = FindNearestArea(tile, centers);
            damage[areaId] += referencePower;
            unseen.TryAdd(areaId, PushOutward(context.World.MapView, tile, campAnchor));
        }
    }

    /// <summary>Builds the threats of this decision and lets threats without new evidence fade out.</summary>
    /// <remarks>
    /// Damage counts only in areas without a visible target, because a visible attacker already
    /// explains it. Without new evidence, a threat fades over a few seconds instead of vanishing
    /// when the attacker drops out of sight for a moment.
    /// </remarks>
    private IReadOnlyDictionary<int, CampSectorThreat> Remember(int tick, IEnumerable<int> areaIds,
        IReadOnlyDictionary<int, int> ground, IReadOnlyDictionary<int, int> air,
        IReadOnlyDictionary<int, int> damage, IReadOnlyDictionary<int, List<AiMobileObservation>> enemies,
        IReadOnlyDictionary<int, List<AiStructureObservation>> structures, IReadOnlyDictionary<int, Point> unseen)
    {
        var threats = new Dictionary<int, CampSectorThreat>();
        foreach (int areaId in areaIds)
        {
            bool hasTargets = enemies[areaId].Count > 0 || structures[areaId].Count > 0;
            int groundPower = hasTargets ? ground[areaId] : Math.Max(ground[areaId], damage[areaId]);
            int airPower = air[areaId];
            Point? unseenAttack = !hasTargets && unseen.TryGetValue(areaId, out Point tile) ? tile : null;
            if (groundPower + airPower > 0)
            {
                _recent[areaId] = (tick, groundPower, airPower, unseenAttack);
            }
            else if (_recent.TryGetValue(areaId, out var recent) && tick - recent.Tick <= QuietTicks)
            {
                int remaining = QuietTicks - (tick - recent.Tick);
                groundPower = Math.Max(1, recent.Ground * remaining / QuietTicks);
                airPower = recent.Air * remaining / QuietTicks;
                unseenAttack = recent.UnseenAttack;
            }
            else
            {
                _recent.Remove(areaId);
                continue;
            }

            threats.Add(areaId, new CampSectorThreat(groundPower, airPower,
                enemies[areaId], structures[areaId], unseenAttack));
        }

        return threats;
    }

    /// <summary>Finds the area whose center a visible enemy reaches most cheaply.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="enemy">The visible enemy.</param>
    /// <param name="tile">The enemy's tile.</param>
    /// <param name="centers">The area centers.</param>
    /// <param name="innerRoute">The already searched route of a ground enemy to the inner camp.</param>
    /// <returns>The area, or null when the enemy can neither reach nor fire at any center.</returns>
    private int? FindArea(DecisionContext context, AiMobileObservation enemy, Point tile,
        IReadOnlyDictionary<int, Point> centers, AiPathQueryResult? innerRoute)
    {
        int? best = null;
        int bestCost = int.MaxValue;
        foreach ((int areaId, Point center) in centers)
        {
            int distance = Distance(tile, center);
            if (areaId != InnerAreaId && distance > ApproachRadiusInTiles)
            {
                continue;
            }

            int cost = distance * 10;
            if (!enemy.IsAirborne)
            {
                AiPathQueryResult route = areaId == InnerAreaId && innerRoute is { } known
                    ? known
                    : _routes.FindPathCost(context.World.Spatial, enemy.DefinitionId, tile, center, RouteSearchBudget);
                if (route.Status == AiSpatialQueryStatus.Unreachable)
                {
                    if (!context.World.Spatial.CanUnitCoverGround(enemy.DefinitionId,
                            enemy.PrototypeConfigurationWord, enemy.Position,
                            AiGeometry.GetPosition(center)))
                    {
                        continue;
                    }

                    cost += 50;
                }
                else
                {
                    cost = route.Cost ?? cost + 100;
                }
            }

            if (cost < bestCost)
            {
                best = areaId;
                bestCost = cost;
            }
        }

        return best;
    }

    /// <summary>Checks whether a ground enemy that cannot reach the camp can still fire at an own asset.</summary>
    private static bool CanFireAtCamp(DecisionContext context, AiMobileObservation enemy, Point campAccess) =>
        context.World.OwnStructureObservations.Any(structure =>
            Distance(campAccess, AiGeometry.GetTile(structure.Position)) <= 25 &&
            context.World.Spatial.CanUnitCoverGround(enemy.DefinitionId,
                enemy.PrototypeConfigurationWord, enemy.Position, structure.Position)) ||
        context.World.OwnUnitObservations.Any(unit =>
            Distance(campAccess, AiGeometry.GetCell(unit.Position)) <= 25 &&
            context.World.Spatial.CanUnitCoverGround(enemy.DefinitionId,
                enemy.PrototypeConfigurationWord, enemy.Position, unit.Position));

    /// <summary>Checks whether a tile lies close enough to an area center to count while its enemy waits.</summary>
    private static bool IsNearArea(Point tile, IReadOnlyDictionary<int, Point> centers) =>
        centers.Values.Any(center => Distance(tile, center) <= WaitingThreatRadiusInTiles);

    /// <summary>Checks whether an armed enemy is close enough to fire at an own building or unit of the camp.</summary>
    private static bool CanReachAsset(AiMobileObservation enemy, Point tile, IReadOnlyList<Point> assets)
    {
        if (!CombatLoadoutResolver.TryResolve(enemy.DefinitionId, enemy.PrototypeConfigurationWord,
                out CombatDefinition? combat))
        {
            return false;
        }

        int reach = ReachOf(combat);
        return reach > 0 && assets.Any(asset => Distance(asset, tile) <= reach);
    }

    /// <summary>Gets the tiles of own structures and units inside the camp radius.</summary>
    private static Point[] FindCampAssets(DecisionContext context, Point campAnchor) =>
    [
        .. context.World.OwnStructureObservations
            .Select(structure => AiGeometry.GetTile(structure.Position))
            .Concat(context.World.OwnUnitObservations.Select(unit => AiGeometry.GetCell(unit.Position)))
            .Where(tile => Distance(tile, campAnchor) <= CampRadiusInTiles),
    ];

    /// <summary>Checks whether an enemy structure is armed and close enough to fire at an own asset.</summary>
    private static bool IsTowerThreat(int definitionId, Point tile, Point campAnchor, IReadOnlyList<Point> assets)
    {
        if (Distance(tile, campAnchor) > CampRadiusInTiles ||
            !CombatDefinitionCatalog.TryGet(definitionId, out CombatDefinition? combat))
        {
            return false;
        }

        int reach = ReachOf(combat);
        return reach > 0 && assets.Any(asset => Distance(asset, tile) <= reach);
    }

    /// <summary>Gets the distance in tiles at which a fighter may hit a target, or zero when it is unarmed.</summary>
    private static int ReachOf(CombatDefinition combat) =>
        combat.IsArmed && combat.HasUsableRange
            ? combat.MaximumRangeInPixels / CombatDefinition.PixelsPerTile + ReachMarginInTiles : 0;

    /// <summary>Moves a damaged tile away from the headquarters, where a hidden attacker most likely stands.</summary>
    private static Point PushOutward(AiMapView map, Point tile, Point campAnchor)
    {
        var pushed = new Point(
            tile.X + Math.Sign(tile.X - campAnchor.X) * InvestigationReachInTiles,
            tile.Y + Math.Sign(tile.Y - campAnchor.Y) * InvestigationReachInTiles);
        return map.IsInside(pushed.X, pushed.Y) ? pushed : tile;
    }

    /// <summary>Finds the closest area center to one tile.</summary>
    private static int FindNearestArea(Point tile, IReadOnlyDictionary<int, Point> centers)
    {
        int best = InnerAreaId;
        int bestDistance = int.MaxValue;
        foreach ((int areaId, Point center) in centers)
        {
            int distance = Distance(tile, center);
            if (distance >= bestDistance)
            {
                continue;
            }

            best = areaId;
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
