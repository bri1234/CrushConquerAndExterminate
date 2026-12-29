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

using GameAi.AiBotArgon.Managers.Scout;
using GameAi.AiBotArgon.Perception;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Splits the army into search squads that hunt the last known enemies and search the map for the rest.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><b>Squads:</b> every unit stronger than any remembered enemy unit forms a squad of its own,
/// the other units squads of <see cref="MinimumSquadUnits"/> that stand within <see cref="JoinRadiusInTiles"/> of
/// each other, up to <see cref="MaximumSquads"/> squads. A unit left over joins the nearest squad formed in the same
/// decision within that radius, or waits at home, where new units appear, until it can form a squad of its own. A
/// squad therefore stays together, and its center means something. A squad that no longer keeps the rule, because
/// members were lost or a stronger enemy was seen, is dissolved, and its units are assigned again.</description></item>
/// <item><description><b>Hunt:</b> every enemy ground unit remembered at a current position that the army can reach
/// is hunted by the nearest squad that does not hunt yet and at least matches the remembered enemies around it. An
/// enemy within the engagement radius of a hunted one counts as hunted as well, and one whose tile a stuck squad gave
/// up rests like a sample. A squad that finds no region to
/// search helps to hunt the nearest such enemy, for example everywhere without fog.</description></item>
/// <item><description><b>Search:</b> a squad without a target takes the region whose least recently seen sample is
/// oldest, less <see cref="TravelTicksPerTile"/> for every tile of the way, and drives to that sample until it sees
/// it. Regions that another squad or the scout searches come only when no other region is left, and a sample another
/// squad drives to is never chosen. A sample seen or given up within <see cref="RevisitTicks"/> rests, and so does a
/// sample near remembered enemies stronger than the squad.</description></item>
/// <item><description><b>Aircraft:</b> a remembered enemy aircraft is hunted only once no enemy ground unit is
/// known, and is recorded once before. Ground weapons hit a landed aircraft, and an idle aircraft lands; in the A9
/// matrix of two against two, a match stayed undecided for 15 min because the enemy's last units were two air
/// transports parked beside the technology bunkers that had released them.</description></item>
/// <item><description><b>Unreachable:</b> a region with no sample the army can reach on the ground and a remembered
/// enemy unit it cannot reach are recorded once each; they wait for transport.</description></item>
/// </list>
/// The reachable tiles are measured from an own ground unit once a minute, ignoring the fog, because the terrain is
/// part of the map.
/// </remarks>
internal sealed class EliminationSearch
{
    /// <summary>The fewest units of a squad without a unit stronger than every remembered enemy unit.</summary>
    internal const int MinimumSquadUnits = 3;

    /// <summary>The most squads that search at the same time, which bounds the commands they need.</summary>
    internal const int MaximumSquads = 6;

    /// <summary>
    /// How close units have to stand to form a squad or to join one: the awareness radius, within which a squad
    /// sees and fights together.
    /// </summary>
    internal const int JoinRadiusInTiles = SquadTargeting.AwarenessRadiusInTiles;

    /// <summary>
    /// How much older a farther region has to be, per tile of the way, to come first: about the time a squad needs
    /// to cross a tile.
    /// </summary>
    internal const int TravelTicksPerTile = 30;

    /// <summary>How long a sample that was seen or given up rests: two minutes, as for the scout.</summary>
    internal const int RevisitTicks = ScoutRoute.RevisitTicks;

    /// <summary>How far a hunted enemy has to move before the squad drives to its new position.</summary>
    private const int HuntMoveTiles = 4;

    /// <summary>How often the reachable tiles are measured again: once a minute.</summary>
    private const int ReachRefreshTicks = 60 * GameRules.TicksPerSecond;

    private readonly List<SearchSquad> _squads = [];
    private readonly SquadOrders _waitingOrders = new();

    /// <summary>The tick each look tile was given up, so that it rests.</summary>
    private readonly Dictionary<Point, int> _givenUpTiles = [];
    /// <summary>The regions and enemy units recorded as unreachable, so that each is recorded once.</summary>
    private readonly HashSet<int> _unreachableRegions = [];
    private readonly HashSet<Guid> _unreachableUnits = [];
    private AiPathCostMap? _reach;
    private int _reachTick;
    private int _nextSquadId = 1;

    /// <summary>Gets the search squads, in the order they were formed.</summary>
    internal IReadOnlyList<SearchSquad> Squads => _squads;

    /// <summary>Gets the number of regions found unreachable on the ground so far.</summary>
    internal int UnreachableRegions => _unreachableRegions.Count;

    /// <summary>Dissolves every squad, because the army leaves the search.</summary>
    internal void Clear() => _squads.Clear();

    /// <summary>Lists the units a camp that asks for units back gets.</summary>
    /// <param name="owned">The units the combat manager owns.</param>
    /// <param name="home">The own headquarters tile.</param>
    /// <param name="radius">The distance from home within which a squad turns back when the camp recalls it.</param>
    /// <param name="isUrgent">Whether the camp recalls its units rather than only lacking defenders.</param>
    /// <returns>The units without a squad and, when the recall is urgent, the members of squads near home.</returns>
    internal IEnumerable<Guid> FindRecalled(IEnumerable<Guid> owned, Point home, int radius, bool isUrgent) =>
        owned.Where(unitId => _squads.FirstOrDefault(squad => squad.Members.Contains(unitId)) is not { } squad ||
            isUrgent && Distance(squad.Center, home) <= radius);

    /// <summary>Organizes the squads, gives them their targets and runs them for one decision.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="owned">The living units of the combat manager, ordered by identifier.</param>
    /// <param name="home">The own headquarters tile, to which squads retreat.</param>
    internal void Update(DecisionContext context, IReadOnlyList<AiMobileObservation> owned, Point home)
    {
        bool isReachNew = MeasureReach(context.World, owned);
        Dictionary<Guid, AiMobileObservation> units = owned.ToDictionary(unit => unit.Id);
        List<AiMobileObservation> waiting = Organize(context, units);
        _waitingOrders.Move(context, [.. waiting.Where(unit => Distance(TileOf(unit), home) > JoinRadiusInTiles)],
            home);

        var members = new Dictionary<SearchSquad, AiMobileObservation[]>();
        foreach (SearchSquad squad in _squads)
        {
            members[squad] = [.. squad.Members.Order().Select(unitId => units[unitId])];
            squad.Measure(context, members[squad]);
        }

        if (_reach is not null)
        {
            if (isReachNew)
            {
                ReportUnreachableRegions(context);
            }

            ReleaseTargets(context);
            AssignHunts(context);
            foreach (SearchSquad squad in _squads.Where(squad =>
                         squad.Target is null && squad.State != SearchSquadState.Retreating))
            {
                AssignRegion(context, squad);
            }
        }

        foreach (SearchSquad squad in _squads)
        {
            squad.Update(context, members[squad], home);
        }
    }

    /// <summary>Measures, at most once a minute, which tiles the army can reach on the ground.</summary>
    /// <returns>True when a new measurement was taken.</returns>
    private bool MeasureReach(AiWorldView world, IReadOnlyList<AiMobileObservation> owned)
    {
        if (_reach is not null && world.CurrentTick - _reachTick <= ReachRefreshTicks ||
            owned.FirstOrDefault(unit => !unit.IsAirborne && !unit.IsLeavingProducer &&
                unit.ContainerEntityId is null) is not { } pathfinder)
        {
            return false;
        }

        Point start = AiGeometry.GetCell(pathfinder.Position);
        AiPathCostMap reach = world.CreateSpatialQueries(ignoreFogOfWar: true)
            .FindPathCosts(pathfinder.DefinitionId, start, int.MaxValue);

        // A unit on an unusable tile measures nothing, so the next decision tries again.
        if (reach.GetCost(start) is null)
        {
            return false;
        }

        _reach = reach;
        _reachTick = world.CurrentTick;
        return true;
    }

    /// <summary>Dissolves squads that break the formation rule and forms squads from the units without one.</summary>
    /// <returns>The units without a squad, which wait at home and drive there when they stand far from it.</returns>
    private List<AiMobileObservation> Organize(DecisionContext context,
        IReadOnlyDictionary<Guid, AiMobileObservation> units)
    {
        int strongestEnemy = context.WorldModel.EnemyUnits
            .Select(unit => CombatPower.Of(unit, againstAir: false))
            .DefaultIfEmpty()
            .Max();
        string? before = context.World.Decisions.IsEnabled ? Describe(_squads) : null;
        foreach (SearchSquad squad in _squads.ToArray())
        {
            squad.KeepOnly(units.Keys);
            AiMobileObservation[] members = [.. squad.Members.Select(unitId => units[unitId])];
            if (members.Length < MinimumSquadUnits && !members.Any(unit => IsStrong(unit, strongestEnemy)))
            {
                _squads.Remove(squad);
            }
        }

        int formerSquads = _squads.Count;
        HashSet<Guid> assigned = [.. _squads.SelectMany(squad => squad.Members)];
        List<AiMobileObservation> pool = [.. units.Values
            .Where(unit => !assigned.Contains(unit.Id))
            .OrderByDescending(unit => IsStrong(unit, strongestEnemy))
            .ThenByDescending(unit => CombatPower.Of(unit, againstAir: false))
            .ThenBy(unit => unit.Id)];
        foreach (AiMobileObservation unit in pool.ToArray())
        {
            if (_squads.Count == MaximumSquads || !pool.Contains(unit))
            {
                continue;
            }

            bool isStrong = IsStrong(unit, strongestEnemy);
            AiMobileObservation[] group = isStrong
                ? [unit]
                : [.. pool
                    .Where(other => !IsStrong(other, strongestEnemy) &&
                        Distance(TileOf(other), TileOf(unit)) <= JoinRadiusInTiles)
                    .OrderBy(other => SquadTargeting.SquaredDistance(TileOf(other), TileOf(unit)))
                    .ThenBy(other => other.Id)
                    .Take(MinimumSquadUnits)];
            if (isStrong || group.Length == MinimumSquadUnits)
            {
                _squads.Add(new SearchSquad(_nextSquadId++, group.Select(member => member.Id)));
                pool.RemoveAll(group.Contains);
            }
        }

        foreach (AiMobileObservation unit in pool.ToArray())
        {
            if (_squads
                    .Skip(formerSquads)
                    .Select(squad => (Squad: squad, Distance: Distance(CenterOf(squad, units), TileOf(unit))))
                    .Where(candidate => candidate.Distance <= JoinRadiusInTiles)
                    .OrderBy(candidate => candidate.Distance)
                    .ThenBy(candidate => candidate.Squad.Id)
                    .Select(candidate => candidate.Squad)
                    .FirstOrDefault() is { } nearest)
            {
                nearest.Add(unit.Id);
                pool.Remove(unit);
            }
        }

        if (before is not null && Describe(_squads) is var after && after != before)
        {
            context.World.Decisions.Record(nameof(CombatManager), "SearchSquads",
                "the army searches in squads of three units, or alone where a unit is stronger than every remembered enemy",
                values: new Dictionary<string, object?>
                {
                    ["squads"] = after,
                    ["units"] = units.Count,
                    ["waiting"] = pool.Count,
                    ["strongestEnemy"] = strongestEnemy,
                });
        }

        return pool;
    }

    /// <summary>Records once each region in which the army can reach no sample on the ground.</summary>
    private void ReportUnreachableRegions(DecisionContext context)
    {
        if (context.WorldModel.Exploration is not { } exploration)
        {
            return;
        }

        for (int regionId = 1; regionId <= exploration.RegionCount; regionId++)
        {
            if (_unreachableRegions.Contains(regionId) ||
                exploration.GetSamples(regionId).Any(sample => FindReachable(context, sample) is not null))
            {
                continue;
            }

            _unreachableRegions.Add(regionId);
            context.World.Decisions.Record(nameof(CombatManager), "RegionUnreachable",
                "no sample of the region can be reached on the ground; it waits for aircraft and transport",
                values: new Dictionary<string, object?>
                {
                    ["regionId"] = regionId,
                    ["center"] = exploration.GetSamples(regionId)[0],
                });
        }
    }

    /// <summary>Takes away targets that were reached, are gone, became too dangerous, or that a stuck squad gives up.</summary>
    private void ReleaseTargets(DecisionContext context)
    {
        foreach (SearchSquad squad in _squads)
        {
            if (squad.Target is not { } target)
            {
                continue;
            }

            if (squad.IsStuck)
            {
                _givenUpTiles[target.LookTile] = context.CurrentTick;
                GiveUp(context, squad, target, "the squad made no progress for thirty seconds");
            }
            else if (EnemyPowerNear(context.WorldModel, target.LookTile) > squad.OwnPower)
            {
                GiveUp(context, squad, target, "stronger enemies are known near the target");
            }
            else if (target.Kind == SearchTargetKind.Hunt)
            {
                FollowHunt(context, squad, target);
            }
            else if (IsVisible(context, target.LookTile))
            {
                squad.Assign(null, context.CurrentTick);
            }
        }
    }

    /// <summary>Takes a target away from a squad and records why.</summary>
    private static void GiveUp(DecisionContext context, SearchSquad squad, SearchTarget target, string reason)
    {
        squad.Assign(null, context.CurrentTick);
        context.World.Decisions.Record(nameof(CombatManager), "GiveUpSearchTarget", reason,
            values: Describe(squad, target));
    }

    /// <summary>
    /// Ends a hunt whose enemy is gone, is not where it was seen or cannot be reached, and follows an enemy that was
    /// seen farther than <see cref="HuntMoveTiles"/> from where the squad drives.
    /// </summary>
    private void FollowHunt(DecisionContext context, SearchSquad squad, SearchTarget target)
    {
        RememberedUnit? unit = context.WorldModel.EnemyUnits.FirstOrDefault(unit => unit.Id == target.UnitId);
        Point? tile = unit is { IsPositionStale: false } ? AiGeometry.GetTile(unit.Position) : null;
        if (tile is not Point current || FindReachable(context, current) is not Point reachable)
        {
            squad.Assign(null, context.CurrentTick);
        }
        else if (Distance(current, target.LookTile) > HuntMoveTiles)
        {
            squad.Assign(target with { Tile = reachable, LookTile = current, RegionId = RegionOf(context, current) },
                context.CurrentTick);
        }
    }

    /// <summary>Sends the nearest fitting squad after every remembered enemy ground unit that nobody hunts yet.</summary>
    private void AssignHunts(DecisionContext context)
    {
        const int engagementRadiusSquared = SquadTargeting.EngagementRadiusInTiles * SquadTargeting.EngagementRadiusInTiles;
        bool huntsAircraft = !context.WorldModel.EnemyUnits.Any(unit => !unit.IsPositionStale &&
            unit.Kind != ProductionProductKind.Aircraft);
        RememberedUnit[] waitingAircraft = huntsAircraft ? [] : [.. context.WorldModel.EnemyUnits
            .Where(unit => !unit.IsPositionStale && unit.Kind == ProductionProductKind.Aircraft)
            .OrderBy(unit => unit.Id)];
        foreach (RememberedUnit aircraft in waitingAircraft)
        {
            ReportUnreachableUnit(context, aircraft, AiGeometry.GetTile(aircraft.Position),
                "a remembered enemy aircraft is hunted only once no enemy ground unit is known");
        }

        foreach (RememberedUnit unit in Huntable(context.WorldModel))
        {
            Point tile = AiGeometry.GetTile(unit.Position);
            if (FindReachable(context, tile) is not Point reachable)
            {
                ReportUnreachableUnit(context, unit, tile,
                    "a remembered enemy unit cannot be reached on the ground; it waits for transport");
                continue;
            }

            if (IsGivenUp(context, tile))
            {
                continue;
            }

            if (_squads.Any(squad => squad.Target is { Kind: SearchTargetKind.Hunt } hunt &&
                    SquadTargeting.SquaredDistance(hunt.LookTile, tile) <= engagementRadiusSquared))
            {
                continue;
            }

            int enemyPower = EnemyPowerNear(context.WorldModel, tile);
            if (_squads
                    .Where(squad => squad.Target?.Kind != SearchTargetKind.Hunt &&
                        squad.State != SearchSquadState.Retreating && squad.OwnPower >= enemyPower)
                    .OrderBy(squad => SquadTargeting.SquaredDistance(squad.Center, tile))
                    .ThenBy(squad => squad.Id)
                    .FirstOrDefault() is not { } hunter)
            {
                continue;
            }

            var target = new SearchTarget(SearchTargetKind.Hunt, reachable, tile, RegionOf(context, tile), unit.Id);
            hunter.Assign(target, context.CurrentTick);
            context.World.Decisions.Record(nameof(CombatManager), "SearchTarget",
                "the nearest squad that matches the enemies there hunts a remembered enemy", targetId: unit.Id,
                values: Describe(hunter, target));
        }
    }

    /// <summary>Records once that a remembered enemy unit cannot be reached on the ground.</summary>
    private void ReportUnreachableUnit(DecisionContext context, RememberedUnit unit, Point tile, string reason)
    {
        if (!_unreachableUnits.Add(unit.Id))
        {
            return;
        }

        context.World.Decisions.Record(nameof(CombatManager), "EnemyUnreachable", reason, targetId: unit.Id,
            values: new Dictionary<string, object?> { ["tile"] = tile, ["regionId"] = RegionOf(context, tile) });
    }

    /// <summary>Sends a squad to the oldest reachable region, weighted by distance, preferring one nobody searches.</summary>
    private void AssignRegion(DecisionContext context, SearchSquad squad)
    {
        if (context.WorldModel.Exploration is not { } exploration)
        {
            return;
        }

        SearchTarget[] others = [.. _squads
            .Where(other => other != squad && other.Target is not null)
            .Select(other => other.Target!)];
        HashSet<int> takenRegions = [.. others.Select(other => other.RegionId)];
        if (context.Manager<ScoutManager>().Target is { } scoutTarget)
        {
            takenRegions.Add(RegionOf(context, scoutTarget.LookTile));
        }

        HashSet<Point> takenTiles = [.. others.Select(other => other.LookTile)];
        SearchTarget? target = ChooseRegion(context, exploration, squad, takenRegions, takenTiles) ??
            ChooseRegion(context, exploration, squad, new HashSet<int>(), takenTiles);
        if (target is not null)
        {
            squad.Assign(target, context.CurrentTick);
            context.World.Decisions.Record(nameof(CombatManager), "SearchTarget",
                "the least recently seen reachable region, weighted by its distance", values: Describe(squad, target));
            return;
        }

        AssignNearestHunt(context, squad);
    }

    /// <summary>Lets a squad without a region to search help to hunt the nearest enemy it matches.</summary>
    private void AssignNearestHunt(DecisionContext context, SearchSquad squad)
    {
        foreach (RememberedUnit unit in Huntable(context.WorldModel)
                     .OrderBy(unit => SquadTargeting.SquaredDistance(AiGeometry.GetTile(unit.Position), squad.Center))
                     .ThenBy(unit => unit.Id))
        {
            Point tile = AiGeometry.GetTile(unit.Position);
            if (!IsGivenUp(context, tile) && EnemyPowerNear(context.WorldModel, tile) <= squad.OwnPower &&
                FindReachable(context, tile) is Point reachable)
            {
                var target = new SearchTarget(SearchTargetKind.Hunt, reachable, tile, RegionOf(context, tile), unit.Id);
                squad.Assign(target, context.CurrentTick);
                context.World.Decisions.Record(nameof(CombatManager), "SearchTarget",
                    "no region is left to search, so the squad helps to hunt the nearest remembered enemy",
                    targetId: unit.Id, values: Describe(squad, target));
                return;
            }
        }
    }

    /// <summary>
    /// Gets the enemy ground units remembered at a current position, or the aircraft once no ground unit is left,
    /// ordered by identifier.
    /// </summary>
    private static IEnumerable<RememberedUnit> Huntable(WorldModel model)
    {
        RememberedUnit[] current = [.. model.EnemyUnits.Where(unit => !unit.IsPositionStale).OrderBy(unit => unit.Id)];
        RememberedUnit[] ground = [.. current.Where(unit => unit.Kind != ProductionProductKind.Aircraft)];
        return ground.Length > 0 ? ground : current;
    }

    /// <summary>Chooses the region with the best score among those not taken, and a sample in it nobody drives to.</summary>
    private SearchTarget? ChooseRegion(DecisionContext context, ExplorationMap exploration, SearchSquad squad,
        IReadOnlySet<int> takenRegions, IReadOnlySet<Point> takenTiles)
    {
        SearchTarget? best = null;
        long bestScore = long.MinValue;
        for (int regionId = 1; regionId <= exploration.RegionCount; regionId++)
        {
            if (takenRegions.Contains(regionId) ||
                FindSample(context, exploration, squad, regionId, takenTiles) is not { } sample)
            {
                continue;
            }

            long age = context.CurrentTick - (long)(exploration.GetLastSeenTick(regionId, sample.Index) ?? -1);
            long score = age - (long)TravelTicksPerTile * Distance(squad.Center, sample.Tile);
            if (score > bestScore)
            {
                bestScore = score;
                best = new SearchTarget(SearchTargetKind.Region, sample.Reachable, sample.Tile, regionId, null);
            }
        }

        return best;
    }

    /// <summary>
    /// Finds the least recently seen sample of a region, the nearest among equals, that nobody drives to, does not
    /// rest, is safe for the squad and can be reached.
    /// </summary>
    private (int Index, Point Tile, Point Reachable)? FindSample(DecisionContext context, ExplorationMap exploration,
        SearchSquad squad, int regionId, IReadOnlySet<Point> takenTiles)
    {
        IReadOnlyList<Point> samples = exploration.GetSamples(regionId);
        IEnumerable<int> indices = Enumerable.Range(0, samples.Count)
            .OrderBy(index => exploration.GetLastSeenTick(regionId, index) ?? -1)
            .ThenBy(index => SquadTargeting.SquaredDistance(samples[index], squad.Center))
            .ThenBy(index => index);
        foreach (int index in indices)
        {
            Point tile = samples[index];
            bool isResting = exploration.GetLastSeenTick(regionId, index) is int seen &&
                context.CurrentTick - seen < RevisitTicks || IsGivenUp(context, tile);
            if (!isResting && !takenTiles.Contains(tile) && EnemyPowerNear(context.WorldModel, tile) <= squad.OwnPower &&
                FindReachable(context, tile) is Point reachable)
            {
                return (index, tile, reachable);
            }
        }

        return null;
    }

    /// <summary>Checks whether a stuck squad gave up a target at a tile within <see cref="RevisitTicks"/>.</summary>
    private bool IsGivenUp(DecisionContext context, Point tile) =>
        _givenUpTiles.TryGetValue(tile, out int givenUp) && context.CurrentTick - givenUp < RevisitTicks;

    /// <summary>Sums the remembered enemies within the awareness radius of a tile, units at current positions only.</summary>
    private static int EnemyPowerNear(WorldModel model, Point tile)
    {
        const int radiusSquared = SquadTargeting.AwarenessRadiusInTiles * SquadTargeting.AwarenessRadiusInTiles;
        return model.EnemyUnits
                .Where(unit => !unit.IsPositionStale &&
                    SquadTargeting.SquaredDistance(AiGeometry.GetTile(unit.Position), tile) <= radiusSquared)
                .Sum(unit => CombatPower.Of(unit, againstAir: false)) +
            model.EnemyStructures
                .Where(structure =>
                    SquadTargeting.SquaredDistance(AiGeometry.GetTile(structure.Position), tile) <= radiusSquared)
                .Sum(structure => CombatPower.Of(structure, againstAir: false));
    }

    /// <summary>Checks whether a unit is stronger than every remembered enemy unit.</summary>
    private static bool IsStrong(AiMobileObservation unit, int strongestEnemy) =>
        CombatPower.Of(unit, againstAir: false) > strongestEnemy;

    /// <summary>Finds the reachable tile nearest to a tile, within the search radius of <see cref="CombatRoute"/>.</summary>
    private Point? FindReachable(DecisionContext context, Point tile) =>
        _reach is null ? null : CombatRoute.FindReachable(_reach, context.World.MapView, tile);

    /// <summary>Checks whether a tile is visible right now.</summary>
    private static bool IsVisible(DecisionContext context, Point tile) =>
        context.World.MapView.IsInside(tile.X, tile.Y) &&
        context.World.MapView.GetVisibility(tile.X, tile.Y) == FogOfWarTileState.Visible;

    /// <summary>Gets the region of a tile, or zero outside every region or without regions.</summary>
    private static int RegionOf(DecisionContext context, Point tile) =>
        context.WorldModel.Regions is { } regions && (uint)tile.X < (uint)regions.WidthInTiles &&
        (uint)tile.Y < (uint)regions.HeightInTiles
            ? regions.GetRegionId(tile.X, tile.Y)
            : 0;

    /// <summary>Gets the average tile of a squad's members.</summary>
    private static Point CenterOf(SearchSquad squad, IReadOnlyDictionary<Guid, AiMobileObservation> units) =>
        new((int)squad.Members.Average(unitId => TileOf(units[unitId]).X),
            (int)squad.Members.Average(unitId => TileOf(units[unitId]).Y));

    /// <summary>Gets the tile of a unit.</summary>
    private static Point TileOf(AiMobileObservation unit) => AiGeometry.GetTile(unit.Position);

    /// <summary>Describes the squads by number and size for the decision log.</summary>
    private static string Describe(IEnumerable<SearchSquad> squads) =>
        string.Join(",", squads.Select(squad => $"{squad.Id}:{squad.Members.Count}"));

    /// <summary>Describes a squad and its target for the decision log.</summary>
    private static Dictionary<string, object?> Describe(SearchSquad squad, SearchTarget target) => new()
    {
        ["squad"] = squad.Id,
        ["members"] = squad.Members.Count,
        ["kind"] = target.Kind.ToString(),
        ["tile"] = target.Tile,
        ["lookTile"] = target.LookTile,
        ["regionId"] = target.RegionId,
        ["center"] = squad.Center,
    };

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
