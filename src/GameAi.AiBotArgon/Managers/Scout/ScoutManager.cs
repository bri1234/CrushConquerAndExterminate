/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/


using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Scout;

/// <summary>Owns one scout vehicle and drives it to where Argon knows least about the enemy.</summary>
/// <remarks>
/// The scout is a vehicle of its own rather than a unit borrowed from the camp defense: the cheapest vehicle
/// is also the fastest, and the camp keeps its defenders. It is ordered once the opening has produced its
/// tanker in an earlier decision and no oil route part waits (<see cref="SupplyManager.HasPendingRouteParts"/>).
/// Both conditions keep the scout out of the income's way: an earlier scout takes the vehicle factory before
/// its upgrade and the tanker, and a scout ordered before a route part delays the mobile extractor or tanker
/// in the same factory, or the power station, because the game pays running orders oldest first. The earlier
/// decision matters because the strategy raises the wanted routes one decision after the opening completes,
/// so the supply manager has requested nothing yet in that one decision. The order does not wait for free resources, because
/// the opening spends every income at once and the scout would wait for minutes. A lost scout is replaced at
/// most once every three minutes. <see cref="ScoutRoute"/> chooses the targets. When the scout vehicle cannot reach an
/// enemy start that is not known to be empty, the scout is the faction's cheapest amphibious vehicle instead: on
/// MLTI_15 the dirt bike never left Argon's island, so under fog the enemy stayed unknown and the army never attacked.
/// <para>
/// Danger is handled through the targets: a target within <see cref="ScoutRoute.SafeDistanceInTiles"/> of a
/// remembered tower, of an armed enemy at a current position, or of a place where the scout was hit is given
/// up, and the next target keeps that distance as well. A hit scout also gives up its target, at most once in
/// <see cref="EvasionTicks"/>, so that it does not drive on past the attacker.
/// </para>
/// <para>
/// Until the scout vehicle exists, one infantry unit of the starting force walks to the nearest enemy start whose
/// status is unknown (<see cref="LeadEarlyScout"/>), and back home once every enemy start is known. The vehicle needs
/// the opening's economy and every pending route part first; under fog against Helium it left the factory after
/// 9:40 (median), and the enemy start stayed unknown for more than 6 min in 65 of 90 matches. An early scout that
/// makes no progress, for example on the island MLTI_15, lets the scout vehicle be ordered as soon as a factory can
/// build it, without waiting for the economy and the route parts.
/// </para>
/// <para>
/// Without fog of war every tile is visible, so the manager orders no scout at all.
/// </para>
/// </remarks>
public sealed class ScoutManager : GameManager, IUnitOwner, IProductionOrderClient
{
    /// <summary>How long a lost scout waits for its replacement: three minutes.</summary>
    private const int ReplacementTicks = 3 * 60 * GameRules.TicksPerSecond;

    /// <summary>How long the place of an attack on the scout stays a danger: two minutes.</summary>
    private const int AttackMemoryTicks = 2 * 60 * GameRules.TicksPerSecond;

    /// <summary>How long a hit scout keeps its new target before another hit makes it turn again: ten seconds.</summary>
    private const int EvasionTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>How long the scout may stay within one tile of a spot before it gives up its target.</summary>
    private const int StuckTicks = 15 * GameRules.TicksPerSecond;

    /// <summary>How long a move order rests before the scout is sent to its target again.</summary>
    private const int RepeatCommandTicks = 5 * GameRules.TicksPerSecond;

    /// <summary>How long an accepted or running order may show no progress before it is given up.</summary>
    private const int OrderTimeoutTicks = 10 * GameRules.TicksPerSecond;

    /// <summary>How long the scout's reach is reused before buildings that appeared since are taken into account.</summary>
    private const int ReachRefreshTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>How far from a target tile a reachable tile is searched, for targets under buildings.</summary>
    private const int ReachSearchRadiusInTiles = 4;

    /// <summary>How close the scout drives to the vantage point of an enemy camp.</summary>
    private const int CampArrivalTiles = 2;

    /// <summary>How long the early scout may stay within one tile of a spot before it gives up: thirty seconds.</summary>
    private const int EarlyScoutStuckTicks = 30 * GameRules.TicksPerSecond;

    private readonly UnitOrderBook _unitOrders = new();
    private readonly ScoutRoute _route = new();
    private readonly List<(Point Tile, int Tick)> _attacks = [];
    private readonly Dictionary<int, StartPositionStatus> _reportedStarts = [];
    private CampBuildingSet? _camp;

    /// <summary>The order for the next scout, from its request until the scout appears.</summary>
    private UnitOrder? _order;

    /// <summary>The production request of <see cref="_order"/> until the game accepted it.</summary>
    private ProductionRequest? _request;

    /// <summary>Since when the order shows no progress, or null while it does.</summary>
    private int? _orderStallTick;

    /// <summary>The tick of the first decision in which the opening had produced its tanker, or null.</summary>
    private int? _economyCompleteTick;

    /// <summary>The tick the last scout was lost, or null while none was.</summary>
    private int? _lostTick;

    private Guid? _scoutId;
    private int _lastHitPoints;

    /// <summary>The tick the scout last turned away because it was hit, or null.</summary>
    private int? _evasionTick;
    private ScoutTarget? _target;

    /// <summary>The tick of the last accepted move order, or null when the current target got none yet.</summary>
    private int? _lastCommandTick;
    private Point _progressTile;
    private int _progressTick;
    private AiPathCostMap? _reach;
    private int _reachTick;

    /// <summary>The infantry unit of the starting force that scouts the enemy starts, or null.</summary>
    private Guid? _earlyScoutId;

    /// <summary>Whether the early scout has done its work or cannot do it.</summary>
    private bool _isEarlyScoutDone;

    /// <summary>
    /// Whether the early scout could not get on toward an enemy start, so that the scout vehicle is ordered as soon as
    /// a factory can build it.
    /// </summary>
    private bool _isEarlyScoutStuck;

    /// <summary>The tile and tick the early scout last made progress from.</summary>
    private (Point Tile, int Tick) _earlyProgress;

    /// <summary>The scout vehicles and the early scout, which no other manager may claim.</summary>
    private readonly HashSet<Guid> _ownedUnitIds = [];

    /// <summary>The early scout once its work is done, published for one decision.</summary>
    private readonly HashSet<Guid> _returnedUnitIds = [];

    /// <summary>Gets the identifiers of the scout vehicles this manager owns.</summary>
    internal IReadOnlySet<Guid> AssignedUnitIds => _unitOrders.AssignedUnitIds;

    /// <summary>Gets the infantry unit that scouts the enemy starts before the scout vehicle exists, or null.</summary>
    internal Guid? EarlyScoutId => _earlyScoutId;

    /// <summary>Gets the early scout given back in this decision, which the camp defense claims.</summary>
    internal IReadOnlySet<Guid> ReturnedUnitIds => _returnedUnitIds;

    /// <inheritdoc/>
    IReadOnlySet<Guid> IUnitOwner.AssignedUnitIds => _ownedUnitIds;

    /// <summary>Gets the scout's current target, or null.</summary>
    internal ScoutTarget? Target => _target;

    /// <summary>Gets whether a scout is ordered and has not left the factory yet.</summary>
    internal bool IsOrdering => _order is not null;

    /// <summary>Takes the early scout from the starting force under fog, before the camp defense claims it.</summary>
    /// <param name="context">The match preparation.</param>
    protected override void OnPrepare(PreparationContext context)
    {
        AiWorldView world = context.World;
        if (context.WorldModel.SeesEverything(world) || world.CurrentTick != 0)
        {
            _isEarlyScoutDone = true;
            return;
        }

        _earlyScoutId = world.OwnUnitObservations
            .Where(unit => unit.Kind == ProductionProductKind.Infantry && CombatPower.Of(unit, againstAir: false) > 0)
            .OrderBy(unit => unit.Id)
            .Select(unit => (Guid?)unit.Id)
            .FirstOrDefault();
        _isEarlyScoutDone = _earlyScoutId is null;
        _ownedUnitIds.UnionWith(_earlyScoutId is Guid id ? [id] : []);
    }

    /// <inheritdoc/>
    protected override void OnDecide(DecisionContext context)
    {
        AiWorldView world = context.World;
        _unitOrders.Update(world, unitId => context.IsOwnedByAnother(this, unitId));
        ReportStartChanges(context);
        _returnedUnitIds.Clear();
        LeadEarlyScout(context);
        _ownedUnitIds.Clear();
        _ownedUnitIds.UnionWith(AssignedUnitIds);
        if (_earlyScoutId is Guid earlyScout)
        {
            _ownedUnitIds.Add(earlyScout);
        }

        bool isEconomyComplete = context.Manager<OpeningManager>().IsEconomyComplete;
        if (context.WorldModel.SeesEverything(world) || !isEconomyComplete && !_isEarlyScoutStuck)
        {
            return;
        }

        if (isEconomyComplete)
        {
            _economyCompleteTick ??= context.CurrentTick;
        }

        CampBuildingSet camp = _camp ??= CampBuildingSet.Resolve(world.Faction);
        AiMobileObservation? scout = world.OwnUnitObservations
            .Where(unit => AssignedUnitIds.Contains(unit.Id))
            .OrderBy(unit => unit.Id)
            .FirstOrDefault();
        UpdateScoutIdentity(context, scout);
        if (scout is null)
        {
            OrderScout(context, camp);
            return;
        }

        Steer(context, camp, scout);
    }

    /// <summary>
    /// Sends an infantry unit of the starting force to the nearest enemy start whose status is unknown, until every
    /// enemy start is known, and then home.
    /// </summary>
    /// <remarks>
    /// The unit is the starting force's armed infantry with the lowest identifier, taken in the preparation. It gives
    /// up when it is lost or makes no progress for <see cref="EarlyScoutStuckTicks"/>, for example on an island.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    private void LeadEarlyScout(DecisionContext context)
    {
        AiWorldView world = context.World;
        if (_isEarlyScoutDone || context.WorldModel.SeesEverything(world))
        {
            return;
        }

        AiMobileObservation? scout = world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == _earlyScoutId);
        if (scout is null)
        {
            EndEarlyScout(context, null, "the early scout was lost");
            return;
        }

        Point tile = AiGeometry.GetTile(scout.Position);
        EnemyStartPosition? unknown = context.WorldModel.EnemyStarts
            .Where(start => start.Status == StartPositionStatus.Unknown)
            .OrderBy(start => Math.Max(Math.Abs(start.Tile.X - tile.X), Math.Abs(start.Tile.Y - tile.Y)))
            .ThenBy(start => start.PlayerId)
            .FirstOrDefault();
        if (_earlyProgress == default && unknown is not null)
        {
            _earlyProgress = (tile, context.CurrentTick);
            Record(world, "EarlyScout", "an infantry unit of the starting force walks to the nearest unknown enemy start",
                scout.Id, values: new Dictionary<string, object?> { ["start"] = unknown.Tile });
        }

        if (unknown is null)
        {
            EndEarlyScout(context, scout, "every enemy start is known");
            return;
        }

        if (Math.Max(Math.Abs(tile.X - _earlyProgress.Tile.X), Math.Abs(tile.Y - _earlyProgress.Tile.Y)) > 1)
        {
            _earlyProgress = (tile, context.CurrentTick);
        }
        else if (context.CurrentTick - _earlyProgress.Tick > EarlyScoutStuckTicks)
        {
            _isEarlyScoutStuck = true;
            EndEarlyScout(context, scout, "the early scout made no progress toward the enemy start");
            return;
        }

        Point destination = AiGeometry.GetTile(scout.Destination);
        if (Math.Max(Math.Abs(destination.X - unknown.Tile.X), Math.Abs(destination.Y - unknown.Tile.Y)) > 2 &&
            context.Commands.RemainingBudget > 0)
        {
            context.Commands.Move(scout.Id, AiGeometry.GetPosition(unknown.Tile));
        }
    }

    /// <summary>Ends the early scout's work and gives it back to the camp defense when it still lives.</summary>
    private void EndEarlyScout(DecisionContext context, AiMobileObservation? scout, string reason)
    {
        _isEarlyScoutDone = true;
        _earlyScoutId = null;
        if (scout is not null)
        {
            _returnedUnitIds.Add(scout.Id);
        }

        Record(context.World, "EarlyScoutEnded", reason, scout?.Id);
    }

    /// <summary>Notices a new or a lost scout.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="scout">The living scout, or null.</param>
    private void UpdateScoutIdentity(DecisionContext context, AiMobileObservation? scout)
    {
        if (scout?.Id == _scoutId)
        {
            return;
        }

        if (_scoutId is Guid lost)
        {
            _lostTick = context.CurrentTick;
            _target = null;
            Record(context.World, "ScoutLost", "the scout no longer exists", lost);
        }

        _scoutId = scout?.Id;
        if (scout is null)
        {
            return;
        }

        if (_order is not null)
        {
            _unitOrders.Cancel(_order);
        }

        _order = null;
        _request = null;
        _orderStallTick = null;
        _reach = null;
        _lastHitPoints = scout.HitPoints;
        _lastCommandTick = null;
        Record(context.World, "ScoutReady", "a scout vehicle left the factory", scout.Id);
    }

    /// <summary>
    /// Orders a scout while none exists, none is ordered, no recent loss holds the replacement back, and no oil
    /// route part waits.
    /// </summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp definitions.</param>
    private void OrderScout(DecisionContext context, CampBuildingSet camp)
    {
        AiWorldView world = context.World;
        if (_order is not null)
        {
            FollowOrder(context, _order);
            return;
        }

        if (ChooseScoutDefinition(context, camp) is not int definitionId)
        {
            return;
        }

        // The game adds a product to a running order of the same kind at the factory instead of starting a new
        // one, so the scout order could not tell its own copy apart from a camp defense order of scout vehicles.
        if (_lostTick is int lostTick && context.CurrentTick - lostTick < ReplacementTicks ||
            !_isEarlyScoutStuck && (context.CurrentTick == _economyCompleteTick ||
                context.Manager<SupplyManager>().HasPendingRouteParts) ||
            world.FindProducers(definitionId).Count == 0 ||
            world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product && order.DefinitionId == definitionId))
        {
            return;
        }

        _order = _unitOrders.OrderUnits(definitionId, 1);
        _order.Activate(world);
        _request = _order.CreateRequest();
        Record(world, "RequestScout", _lostTick is null
                ? "no scout exists yet, the opening's tanker is produced, and no oil route part waits"
                : "the last scout was lost three minutes ago or earlier", _request.Id,
            values: new Dictionary<string, object?>
            {
                ["definitionId"] = definitionId,
                ["resources"] = world.Resources,
            });
        context.Manager<ProductionManager>().Submit(_request, this);
    }

    /// <summary>Chooses the scout vehicle, or an amphibious one when only that reaches an enemy start.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp definitions.</param>
    /// <returns>The definition to order, or null while the needed amphibious vehicle cannot be built yet.</returns>
    private static int? ChooseScoutDefinition(DecisionContext context, CampBuildingSet camp)
    {
        AiWorldView world = context.World;
        int scout = camp.ScoutVehicleDefinitionId;
        if (UnitMovement.AmphibiousDefinitionId(world.Faction) is not int amphibious ||
            world.OwnUnitObservations.OrderBy(unit => unit.Id).FirstOrDefault(unit => !unit.IsAirborne &&
                !unit.IsLeavingProducer && unit.ContainerEntityId is null) is not { } pathfinder)
        {
            return scout;
        }

        Point start = AiGeometry.GetCell(pathfinder.Position);
        AiPathCostMap reach = world.CreateSpatialQueries(ignoreFogOfWar: true).FindPathCosts(scout, start, int.MaxValue);
        bool isAcrossWater = reach.GetCost(start) is not null && context.WorldModel.EnemyStarts.Any(enemy =>
            enemy.Status != StartPositionStatus.Empty && FindReachable(reach, world.MapView, enemy.Tile) is null);
        return !isAcrossWater ? scout
            : world.CanStart(amphibious) ? amphibious
            : null;
    }

    /// <summary>Keeps the scout's request in production and gives up an order that makes no progress.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="order">The scout order.</param>
    private void FollowOrder(DecisionContext context, UnitOrder order)
    {
        if (_request is not null)
        {
            context.Manager<ProductionManager>().Submit(_request, this);
            return;
        }

        // The accepted order shows up a few ticks later and disappears when the scout leaves the factory.
        bool isRunning = context.World.OwnOrders.Any(running =>
            running.Kind == ProductionOrderKind.Product && running.DefinitionId == order.DefinitionId);
        if (order.IsStarted(context.World) && isRunning)
        {
            _orderStallTick = null;
            return;
        }

        _orderStallTick ??= context.CurrentTick;
        if (context.CurrentTick - _orderStallTick < OrderTimeoutTicks)
        {
            return;
        }

        _unitOrders.Cancel(order);
        _order = null;
        _orderStallTick = null;
        Record(context.World, "ScoutOrderLost", "the accepted scout order made no progress for ten seconds");
    }

    /// <summary>Drives the scout to its target and chooses the next target when needed.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp definitions.</param>
    /// <param name="scout">The living scout.</param>
    private void Steer(DecisionContext context, CampBuildingSet camp, AiMobileObservation scout)
    {
        int tick = context.CurrentTick;
        Point tile = AiGeometry.GetTile(scout.Position);
        bool turnsAway = false;
        if (scout.HitPoints < _lastHitPoints)
        {
            _attacks.Add((tile, tick));
            turnsAway = _evasionTick is not int evasionTick || tick - evasionTick >= EvasionTicks;
        }

        _lastHitPoints = scout.HitPoints;
        _attacks.RemoveAll(attack => tick - attack.Tick > AttackMemoryTicks);
        IReadOnlyList<Point> dangers = CollectDangers(context);

        if (_target is { } target)
        {
            string? reason = turnsAway ? "the scout was hit"
                : !ScoutRoute.IsSafe(target.LookTile, dangers) ? "a danger is near the target"
                : IsReached(context.World, tile, target) ? null
                : IsStuck(tile, tick) ? "the scout made no progress for fifteen seconds"
                : "";
            if (reason != "")
            {
                _route.MarkLooked(target, tick);
                _target = null;
                _evasionTick = turnsAway ? tick : _evasionTick;
                if (reason is not null)
                {
                    Record(context.World, "GiveUpScoutTarget", reason, scout.Id, values: Describe(target));
                }
            }
        }

        if (_target is null)
        {
            _target = _route.Choose(CreateSituation(context, camp, scout, dangers));
            if (_target is null)
            {
                return;
            }

            _progressTile = tile;
            _progressTick = tick;
            _lastCommandTick = null;
            Record(context.World, "SelectScoutTarget", Explain(_target.Kind), scout.Id, values: Describe(_target));
        }

        SendToTarget(context, scout, _target);
    }

    /// <summary>Sends the scout to its target, again only when it drives elsewhere for a while.</summary>
    private void SendToTarget(DecisionContext context, AiMobileObservation scout, ScoutTarget target)
    {
        Point destination = AiGeometry.GetTile(scout.Destination);
        bool isHeadingThere = Math.Abs(destination.X - target.Tile.X) <= 1 && Math.Abs(destination.Y - target.Tile.Y) <= 1;
        if (_lastCommandTick is int lastCommandTick &&
            (isHeadingThere || context.CurrentTick - lastCommandTick < RepeatCommandTicks))
        {
            return;
        }

        if (context.Commands.Move(scout.Id, AiGeometry.GetPosition(target.Tile)).Accepted)
        {
            _lastCommandTick = context.CurrentTick;
        }
    }

    /// <summary>
    /// Lists the remembered towers, the remembered armed enemies at current positions, and the places where the
    /// scout was hit.
    /// </summary>
    private List<Point> CollectDangers(DecisionContext context)
    {
        List<Point> dangers = [.. _attacks.Select(attack => attack.Tile)];
        foreach (RememberedStructure structure in context.WorldModel.EnemyStructures.OrderBy(structure => structure.Id))
        {
            if (CombatPower.Of(structure, againstAir: false) > 0)
            {
                dangers.Add(AiGeometry.GetTile(structure.Position));
            }
        }

        foreach (RememberedUnit unit in context.WorldModel.EnemyUnits.OrderBy(unit => unit.Id))
        {
            if (!unit.IsPositionStale && CombatPower.Of(unit, againstAir: false) > 0)
            {
                dangers.Add(AiGeometry.GetTile(unit.Position));
            }
        }

        return dangers;
    }

    /// <summary>Collects what the route needs to choose the next target.</summary>
    private ScoutSituation CreateSituation(DecisionContext context, CampBuildingSet camp, AiMobileObservation scout,
        IReadOnlyList<Point> dangers)
    {
        AiWorldView world = context.World;
        AiPathCostMap reach = GetReach(world, scout);
        Point home = world.OwnStructureObservations
                .Where(structure => structure.DefinitionId == camp.HeadquartersDefinitionId)
                .OrderBy(structure => structure.Id)
                .Select(structure => (Point?)AiGeometry.GetTile(structure.Position))
                .FirstOrDefault() ??
            context.Manager<OpeningManager>().Site?.HeadquartersAnchor ??
            AiGeometry.GetTile(scout.Position);

        // Oil sources are part of the map; only their positions are used, not what stands on them.
        Point[] oilSources = [.. PlacementMapSnapshot.Create(world, ignoreFogOfWar: true).OilPatches
            .Select(patch => AiGeometry.GetTile(patch.Position))];
        return new ScoutSituation(context.CurrentTick, AiGeometry.GetTile(scout.Position), home,
            new Point(world.MapView.WidthInTiles, world.MapView.HeightInTiles), context.WorldModel.EnemyStarts,
            dangers, oilSources, context.WorldModel.Exploration, tile => FindReachable(reach, world.MapView, tile));
    }

    /// <summary>Gets the tiles the scout can reach, measured again once a minute.</summary>
    /// <remarks>
    /// The terrain is part of the map, so the search ignores the fog: the scout's job is to drive into
    /// unexplored terrain, which a search limited to explored tiles would never reach.
    /// </remarks>
    private AiPathCostMap GetReach(AiWorldView world, AiMobileObservation scout)
    {
        if (_reach is not null && world.CurrentTick - _reachTick <= ReachRefreshTicks)
        {
            return _reach;
        }

        Point start = AiGeometry.GetCell(scout.Position);
        AiPathCostMap reach = world.CreateSpatialQueries(ignoreFogOfWar: true)
            .FindPathCosts(scout.DefinitionId, start, int.MaxValue);

        // A scout standing on an unusable tile, for example while it leaves the factory, tries again next time.
        _reach = reach.GetCost(start) is null ? null : reach;
        _reachTick = world.CurrentTick;
        return reach;
    }

    /// <summary>Finds the reachable tile nearest to a target tile, searching outward ring by ring.</summary>
    private static Point? FindReachable(AiPathCostMap reach, AiMapView map, Point target)
    {
        for (int radius = 0; radius <= ReachSearchRadiusInTiles; radius++)
        {
            for (int deltaY = -radius; deltaY <= radius; deltaY++)
            {
                for (int deltaX = -radius; deltaX <= radius; deltaX++)
                {
                    var tile = new Point(target.X + deltaX, target.Y + deltaY);
                    if (Math.Max(Math.Abs(deltaX), Math.Abs(deltaY)) == radius && map.IsInside(tile.X, tile.Y) &&
                        reach.GetCost(tile) is not null)
                    {
                        return tile;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Checks whether the scout has seen what it was sent for.</summary>
    /// <remarks>
    /// The vantage point of an enemy camp must be reached, because the camp lies beyond it; every other target
    /// is reached as soon as its tile is visible.
    /// </remarks>
    private static bool IsReached(AiWorldView world, Point scoutTile, ScoutTarget target) =>
        target.Kind == ScoutTargetKind.EnemyCamp
            ? Math.Max(Math.Abs(scoutTile.X - target.Tile.X), Math.Abs(scoutTile.Y - target.Tile.Y)) <= CampArrivalTiles
            : world.MapView.GetVisibility(target.LookTile.X, target.LookTile.Y) == FogOfWarTileState.Visible;

    /// <summary>Checks whether the scout stayed within one tile of the same spot for too long.</summary>
    private bool IsStuck(Point tile, int tick)
    {
        if (Math.Max(Math.Abs(tile.X - _progressTile.X), Math.Abs(tile.Y - _progressTile.Y)) > 1)
        {
            _progressTile = tile;
            _progressTick = tick;
            return false;
        }

        return tick - _progressTick > StuckTicks;
    }

    /// <summary>Records every change of an enemy start's status, which tells when the enemy was found.</summary>
    private void ReportStartChanges(DecisionContext context)
    {
        foreach (EnemyStartPosition start in context.WorldModel.EnemyStarts)
        {
            if (_reportedStarts.TryGetValue(start.PlayerId, out StartPositionStatus reported) && reported == start.Status ||
                !_reportedStarts.ContainsKey(start.PlayerId) && start.Status == StartPositionStatus.Unknown)
            {
                _reportedStarts[start.PlayerId] = start.Status;
                continue;
            }

            _reportedStarts[start.PlayerId] = start.Status;
            Record(context.World, "EnemyStartStatus", "what is known about an enemy start changed",
                values: new Dictionary<string, object?>
                {
                    ["playerId"] = start.PlayerId,
                    ["tile"] = start.Tile,
                    ["status"] = start.Status.ToString(),
                    ["scoutId"] = _scoutId,
                });
        }
    }

    /// <summary>Explains why a target of a kind was chosen.</summary>
    private static string Explain(ScoutTargetKind kind) => kind switch
    {
        ScoutTargetKind.EnemyStart => "nearest enemy start that nobody has seen",
        ScoutTargetKind.EnemyCamp => "an enemy camp was not looked at for two minutes",
        ScoutTargetKind.Expansion => "free oil source nearest to an enemy camp",
        _ => "least recently seen part of the map",
    };

    /// <summary>Describes a target for the decision log.</summary>
    private static Dictionary<string, object?> Describe(ScoutTarget target) => new()
    {
        ["kind"] = target.Kind.ToString(),
        ["tile"] = target.Tile,
        ["lookTile"] = target.LookTile,
        ["playerId"] = target.PlayerId,
    };

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        entries.Add(State("Scout", new Dictionary<string, object?>
        {
            ["scoutId"] = _scoutId,
            ["targetKind"] = _target?.Kind.ToString(),
            ["targetTile"] = _target?.Tile,
            ["lookTile"] = _target?.LookTile,
            ["ordered"] = _order is not null,
            ["lostTick"] = _lostTick,
        }));
    }

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (result.Accepted && _request?.Id == requestId)
        {
            _request = null;
        }
    }
}
