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
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameAi.BuildingPlacement.Opening;
using GameCoreLib;
using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Supply;

/// <summary>Maintains the oil routes and builds additional routes requested by strategy.</summary>
/// <remarks>
/// The opening owns the first extractor and its tanker order. Once that tanker is produced, this manager
/// deploys further extractors, supplies each route and replaces lost or exhausted route parts, while the
/// opening builds the rest of the camp. A skill level below Extreme may allow fewer tankers per route
/// (<see cref="SkillHandicap.MaximumTankersPerRoute"/>).
/// Tankers ordinarily choose their own shuttles; explicit assignments move empty spare tankers, together with the
/// power station of their new route, and send a tanker that still delivers to a farther station to its route's own.
/// The power station of a new route is ordered as soon as its mobile extractor is ordered, next to the source the
/// extractor was ordered for, so that tankers serve the extractor from its first barrel on. A new route waits until
/// the others have all their tankers, unless the configuration expands early
/// (<see cref="StrategyManager.ExpandsEarly"/>); such a configuration also takes sources a third farther away
/// (<see cref="StrategyManager.SourceRouteCost"/>).
/// </remarks>
public sealed class SupplyManager : GameManager, IProductionOrderClient
{
    /// <summary>The maximum cost of a source-to-camp route for a new extractor.</summary>
    internal const int MaximumSourceRouteCost = 390;

    /// <summary>The maximum route cost for a new extractor where the configuration expands early, a third more than
    /// <see cref="MaximumSourceRouteCost"/>.</summary>
    internal const int LongSourceRouteCost = 520;

    /// <summary>How often the supply manager checks whether the routes need an outpost: every 30 s.</summary>
    private const int OutpostCheckTicks = 30 * GameRules.TicksPerSecond;

    /// <summary>
    /// The oil below which a route no longer counts as lasting when an outpost is considered: about what a route
    /// delivers while an outpost is built.
    /// </summary>
    private const int LastingOil = 8000;

    /// <summary>
    /// How many times the price of an outpost the oil left in the camp keeps before an outpost is planned, in percent.
    /// </summary>
    /// <remarks>
    /// The outpost is paid from the camp's last oil, and the camp's defense and rebuilding come before it. With low
    /// deposits, a camp with a single source planned its outpost with 8000 oil left, less than the outpost's upgrades,
    /// vehicle and first route cost; on the low-oil harness of B9, 5 of the 8 camps of this kind whose outpost stood
    /// never paid its mobile extractor and power station.
    /// </remarks>
    private const int OutpostOilPercent = 150;

    /// <summary>The most tankers the skill level allows on one route.</summary>
    private readonly int _maximumTankersPerRoute;

    private readonly Dictionary<Guid, OilExtractorDeployment> _deployments = [];

    private readonly TankerAssignmentPlanner _assignments = new();
    private readonly SupplyProductionPlanner _production;
    private OilSourceEvaluator _sources = new(null, null, new HashSet<Guid>());

    private CampBuildingSet? _camp;
    private OilRoute[] _routes = [];

    /// <summary>Gets whether the routes are running low while income can still fund a successor.</summary>
    internal bool NeedsReplacement { get; private set; }
    private (Guid Id, int? Cost)? _expansionSource;

    /// <summary>The outposts at remote sources, created once the camp buildings are known.</summary>
    private OutpostPlanner? _outposts;

    /// <summary>The tick of the next check whether the routes need an outpost.</summary>
    private int _nextOutpostCheckTick;

    /// <summary>The anchor of the camp's headquarters, or null without a camp site.</summary>
    private Point? _campAnchor;

    /// <summary>The most routes that were active at once, which an outpost keeps up when sources run dry.</summary>
    private int _mostRoutes;

    /// <summary>The maximum route cost for a new extractor of this configuration.</summary>
    private int _sourceRouteCost = MaximumSourceRouteCost;

    /// <summary>Creates the manager.</summary>
    /// <param name="maximumTankersPerRoute">The most tankers the skill level allows on one route.</param>
    public SupplyManager(int maximumTankersPerRoute)
    {
        _maximumTankersPerRoute = maximumTankersPerRoute;
        _production = new SupplyProductionPlanner(this, _assignments, FindOutpost);
    }

    /// <summary>Gets the number of active extractors with a power station and at least one tanker.</summary>
    internal int SuppliedRouteCount { get; private set; }

    /// <summary>Gets the number of active extractors missing a station or enough tankers.</summary>
    internal int UndersuppliedRouteCount { get; private set; }

    /// <summary>
    /// Gets whether a route part still waits: a request not yet accepted, money reserved for a power station, or a
    /// mobile extractor or tanker in production.
    /// </summary>
    /// <remarks>
    /// A manager that orders from the vehicle factory waits until this is false, because the factory builds the
    /// route's vehicles one after the other. A power station already ordered needs no wait: the game advances
    /// every running order each tick and serves older orders first when money runs short, so a later order only
    /// takes what the station does not need.
    /// </remarks>
    internal bool HasPendingRouteParts => _production.HasPendingRouteParts;

    /// <summary>Gets whether a safe source is ready for the next strategy-approved oil route.</summary>
    internal bool HasExpansionSource { get; private set; }

    /// <summary>
    /// Gets whether an outpost is under way or has just deployed and still awaits its first route parts
    /// (<see cref="OutpostPlanner.IsAwaitingRoute"/>).
    /// </summary>
    internal bool IsOutpostUnderWay => _production.IsOutpostUnderWay;

    /// <summary>Gets the price of the route parts this manager orders next.</summary>
    /// <remarks>
    /// Every lower <see cref="BudgetClass"/> leaves this amount alone. It is the price of a request not yet accepted
    /// and, while a mobile extractor is on its way, the price of the power station its route will need, which the
    /// production manager holds as a reservation. The game pays running orders oldest first, so a defender order
    /// placed before that power station would take its money until every queued defender is paid. The route parts
    /// belong to <see cref="BudgetClass.Economy"/>, and to <see cref="BudgetClass.Emergency"/> while no route
    /// delivers.
    /// </remarks>
    internal int ReservedResources => _production.ReservedResources;

    /// <summary>Evaluates the terrain regions and finds the oil sources at the edge of the chosen camp.</summary>
    /// <param name="context">The match preparation.</param>
    protected override void OnPrepare(PreparationContext context)
    {
        _camp = CampBuildingSet.Resolve(context.World.Faction);
        OpeningManager opening = context.Manager<OpeningManager>();
        _outposts = new OutpostPlanner(_camp, opening.LostBuildings);
        _sourceRouteCost = context.Manager<StrategyManager>().SourceRouteCost;
        _campAnchor = opening.Site?.HeadquartersAnchor;
        _sources = OilSourceEvaluator.Create(context.World, opening, _camp, _outposts);
    }

    /// <inheritdoc/>
    protected override void OnDecide(DecisionContext context)
    {
        OpeningManager opening = context.Manager<OpeningManager>();
        if (!opening.IsEconomyComplete)
        {
            return;
        }

        CampBuildingSet camp = _camp ??= CampBuildingSet.Resolve(context.World.Faction);
        IReadOnlyList<AiOilPatchObservation> patches = PlacementMapSnapshot.Create(
            context.World, ignoreFogOfWar: true).OilPatches;
        AiMobileObservation[] tankers = context.World.OwnUnitObservations
            .Where(unit => unit.IsOilTanker).OrderBy(unit => unit.Id).ToArray();
        AiStructureObservation[] extractors = context.World.OwnStructureObservations
            .Where(structure => structure.DefinitionId == camp.OilExtractorDefinitionId &&
                structure.State == StructureState.Operational)
            .OrderBy(structure => structure.Id).ToArray();
        AiStructureObservation[] stations = context.World.OwnStructureObservations
            .Where(structure => structure.DefinitionId == camp.PowerStationDefinitionId &&
                structure.State == StructureState.Operational)
            .OrderBy(structure => structure.Id).ToArray();

        DeployMobileExtractors(context, opening, camp, patches);
        AiStructureObservation[] active = extractors
            .Where(extractor => !IsExhausted(extractor, patches)).ToArray();
        RecycleExhaustedExtractors(context, extractors, active, tankers);

        OilRoute[] routes = _routes = [.. OilRoutePlanner.FindRoutes(active, stations, tankers)
            .Select(route => route with { MaximumTankers = _maximumTankersPerRoute })];
        _assignments.ForgetExpiredRefusals(context.CurrentTick);
        _assignments.RecheckBlockedRoutes(context, routes, camp.TankerDefinitionId);
        (SuppliedRouteCount, UndersuppliedRouteCount) = OilRoutePlanner.CountRoutes(routes, _assignments);
        NeedsReplacement = SuppliedRouteCount > 0 &&
            active.Sum(extractor => (long)RemainingOil(extractor, patches)) < LastingOil;

        bool mobileComing = SupplyProductionPlanner.HasExtractorInProgress(context.World, camp);
        if (!mobileComing && _production.PendingDefinitionId != camp.MobileOilExtractorDefinitionId)
        {
            _production.ExtractorDestination = null;
        }

        // A new route waits until every route delivers with all its tankers, unless the configuration expands early;
        // then a route with one tanker is enough.
        StrategyManager strategy = context.Manager<StrategyManager>();
        int desiredRoutes = strategy.DesiredOilRoutes;
        bool mayExpand = active.Length < desiredRoutes &&
            routes.All(route => !_assignments.IsBlocked(route) && route.PowerStation is not null &&
                (route.TankerCount >= route.DesiredTankers || strategy.ExpandsEarly && route.TankerCount > 0)) &&
            stations.Length > 0 && !mobileComing;
        bool checksOutpost = opening.Site is not null && context.CurrentTick >= _nextOutpostCheckTick;
        var (sources, safety, expansion) = _sources.Evaluate(context.World, opening, camp, patches,
            mayExpand, checksOutpost, _sourceRouteCost);
        HasExpansionSource = expansion is not null;
        RecordExpansionSource(context.World, expansion);
        UpdateOutposts(context, opening, active, patches, desiredRoutes, checksOutpost, sources, safety);

        // A tanker the game refused, or that cannot reach a needy route, neither moves nor keeps a new one from coming.
        AiMobileObservation[] usableTankers = [.. tankers.Where(tanker => !_assignments.IsRefused(tanker.Id))];
        bool reassignedTanker = _assignments.AssignSpareTanker(context, routes, usableTankers);
        if (!reassignedTanker)
        {
            _assignments.MoveTankerToRouteStation(context, routes, stations, tankers);
        }

        _production.Update(context, camp, routes, stations, usableTankers, expansion, reassignedTanker,
            mobileComing, SuppliedRouteCount, _outposts);
    }

    /// <summary>Explains a newly chosen expansion source, or that none is chosen any more.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="expansion">The source the supply manager would expand to, with its tanker route cost.</param>
    private void RecordExpansionSource(AiWorldView world, (AiOilPatchObservation Patch, int? Cost)? expansion)
    {
        (Guid Id, int? Cost)? current = expansion is { } chosen ? (chosen.Patch.Id, chosen.Cost) : null;
        if (current == _expansionSource)
        {
            return;
        }

        _expansionSource = current;
        if (expansion is not { } source)
        {
            Record(world, "SelectExpansionSource", "no expansion wanted or no source qualifies");
            return;
        }

        Record(world, "SelectExpansionSource",
            $"best ranked safe source within the route cost limit of {_sourceRouteCost}", source.Patch.Id,
            values: new Dictionary<string, object?>
            {
                ["tile"] = AiGeometry.GetTile(source.Patch.Position),
                ["tankerRouteCost"] = source.Cost,
                ["oil"] = source.Patch.OilContent,
            });
    }

    /// <summary>
    /// Moves every available mobile extractor to its own usable source, preferring the sources within the route
    /// cost limit that justified its order.
    /// </summary>
    private void DeployMobileExtractors(DecisionContext context, OpeningManager opening, CampBuildingSet camp,
        IReadOnlyList<AiOilPatchObservation> patches)
    {
        AiMobileObservation[] vehicles = context.World.OwnUnitObservations
            .Where(unit => AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId))
            .OrderBy(unit => unit.Id).ToArray();
        foreach (Guid vanished in _deployments.Keys.Where(id => vehicles.All(vehicle => vehicle.Id != id)).ToArray())
        {
            _deployments.Remove(vanished);
        }

        if (vehicles.Length == 0)
        {
            return;
        }

        IReadOnlyDictionary<Guid, OilPatchSafety> safety = _sources.RateSources(context.World, opening, camp, patches);
        var chosen = new HashSet<Guid>();
        foreach (AiMobileObservation vehicle in vehicles)
        {
            HashSet<Guid> reserved = vehicles.Where(other => other.Id != vehicle.Id &&
                    other.PendingActionKind == UnitActionKind.DeployOilExtractor)
                .Select(other => other.TargetEntityId).OfType<Guid>().ToHashSet();
            reserved.UnionWith(chosen);

            if (!_deployments.TryGetValue(vehicle.Id, out OilExtractorDeployment? deployment))
            {
                deployment = new OilExtractorDeployment(_sourceRouteCost, _production.ExtractorDestination);
                _deployments.Add(vehicle.Id, deployment);
            }

            deployment.Update(context.World, context.Commands, camp, vehicle, opening.Site,
                safety, reserved);
            if (deployment.Source is Guid source)
            {
                chosen.Add(source);
                _production.ExtractorDestination = source;
            }
        }
    }

    /// <summary>Recycles an empty extractor after its tankers deliver their remaining cargo.</summary>
    private static void RecycleExhaustedExtractors(DecisionContext context,
        IEnumerable<AiStructureObservation> all, IReadOnlyCollection<AiStructureObservation> active,
        IEnumerable<AiMobileObservation> tankers)
    {
        foreach (AiStructureObservation extractor in all.Where(extractor => !active.Contains(extractor)))
        {
            if (tankers.Any(tanker => tanker.TankerOilExtractorId == extractor.Id && tanker.TankContent > 0))
            {
                continue;
            }

            context.Commands.RecycleBuilding(extractor.Id);
            context.World.Decisions.Record(nameof(SupplyManager), "RecycleExtractor",
                "the extractor and its source are exhausted", extractor.Id);
        }
    }

    /// <summary>Checks every 30 s whether the routes need an outpost and advances the outposts.</summary>
    /// <remarks>
    /// The routes need an outpost when the routes that keep at least <see cref="LastingOil"/> and the free sources
    /// within the route limit no longer reach the most routes that were active at once, at most the routes the strategy
    /// wants, or when the oil left in the routes and those sources falls below <see cref="OutpostOilPercent"/> of what
    /// the outpost costs: an outpost keeps the income up, it does not raise it beyond what the camp's sources gave. Against Helium,
    /// outposts built to reach the strategy's routes cost a mobile headquarters in 37 of 90 matches with normal
    /// deposits; on the 17 matches that got worse, Argon won 2 instead of 13, and 11 with this rule. The same held for
    /// the economy configuration in B6: with outposts up to the strategy's routes it earned 2 % more after 30 min on
    /// the calibration set, but won 11 of 24 runs instead of 15 and attacked first at 28:30 instead of 22:51.
    /// </remarks>
    private void UpdateOutposts(DecisionContext context, OpeningManager opening,
        IReadOnlyList<AiStructureObservation> active, IReadOnlyList<AiOilPatchObservation> patches, int desiredRoutes,
        bool checksOutpost, IReadOnlyList<(AiOilPatchObservation Patch, int? Cost)> sources,
        IReadOnlyDictionary<Guid, OilPatchSafety> safety)
    {
        if (opening.Site is not { } site || _outposts is null)
        {
            return;
        }

        _mostRoutes = Math.Max(_mostRoutes, active.Count);
        bool? lacksSources = null;
        if (checksOutpost)
        {
            _nextOutpostCheckTick = context.CurrentTick + OutpostCheckTicks;
            int lasting = active.Count(extractor => RemainingOil(extractor, patches) >= LastingOil);
            (AiOilPatchObservation Patch, int? Cost)[] nearby = [.. sources
                .Where(source => OilSourceEvaluator.IsWithinRouteLimit(source, opening, safety, MaximumSourceRouteCost))];
            long oilLeft = active.Sum(extractor => (long)RemainingOil(extractor, patches)) +
                nearby.Sum(source => source.Patch.IsOilUnlimited ? int.MaxValue : (long)source.Patch.OilContent);
            lacksSources = lasting + nearby.Length < Math.Min(desiredRoutes, _mostRoutes) ||
                oilLeft * 100 < (long)OutpostOilPercent * _outposts.Price(context.World);
        }

        _outposts.Update(context, this, site, lacksSources, HasPendingRouteParts, () =>
        [
            .. sources.Where(source => source.Cost is null || source.Cost > MaximumSourceRouteCost)
                .Select(source => (source.Patch, safety[source.Patch.Id])),
        ]);
    }

    /// <summary>Gets the oil an extractor still holds.</summary>
    /// <param name="extractor">The extractor.</param>
    /// <param name="patches">Every oil source.</param>
    /// <returns>The remaining oil; <see cref="int.MaxValue"/> on a source with unlimited oil.</returns>
    private static int RemainingOil(AiStructureObservation extractor, IReadOnlyList<AiOilPatchObservation> patches)
    {
        AiOilPatchObservation? patch = patches.FirstOrDefault(source => source.IsOccupied &&
            AiGeometry.GetTile(source.Position) == AiGeometry.GetTile(extractor.Position));
        return patch is { IsOilUnlimited: true } ? int.MaxValue : extractor.OilContent;
    }

    /// <summary>Finds the outpost a tile belongs to: the one whose headquarters is nearer than the camp's.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>The outpost headquarters, or null when the tile belongs to the camp or no camp site exists.</returns>
    internal AiStructureObservation? FindOutpost(Point tile) =>
        _outposts is not null && _campAnchor is Point anchor ? _outposts.FindOutpost(tile, anchor) : null;

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        foreach (OilRoute route in _routes)
        {
            entries.Add(State("OilRoute", new Dictionary<string, object?>
            {
                ["extractorId"] = route.Extractor.Id,
                ["extractor"] = AiGeometry.GetTile(route.Extractor.Position),
                ["extractorOil"] = route.Extractor.OilContent,
                ["powerStationId"] = route.PowerStation?.Id,
                ["powerStation"] = route.PowerStation is null ? null : AiGeometry.GetTile(route.PowerStation.Position),
                ["tankers"] = route.TankerCount,
                ["desiredTankers"] = route.DesiredTankers,
            }));
        }

        entries.Add(State("Supply", new Dictionary<string, object?>
        {
            ["suppliedRoutes"] = SuppliedRouteCount,
            ["undersuppliedRoutes"] = UndersuppliedRouteCount,
            ["reservedResources"] = ReservedResources,
            ["expansionSourceId"] = _expansionSource?.Id,
            ["expansionTankerRouteCost"] = _expansionSource?.Cost,
            ["extractorDestinationId"] = _production.ExtractorDestination,
            ["pendingRequestDefinitionId"] = _production.PendingDefinitionId,
        }));
    }

    /// <summary>Recognizes an accepted production command before its order appears in observations.</summary>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (_outposts?.OnCommandResult(requestId, result) == true)
        {
            return;
        }

        _production.OnCommandResult(requestId, result);
    }

    /// <summary>Checks whether an extractor has no oil left.</summary>
    /// <remarks>
    /// The extractor takes the source's oil when it deploys, and the source keeps its old amount until the extractor
    /// leaves; only the extractor's store tells what is left. A source with unlimited oil never runs dry.
    /// </remarks>
    private static bool IsExhausted(AiStructureObservation extractor,
        IReadOnlyList<AiOilPatchObservation> patches) =>
        RemainingOil(extractor, patches) == 0;
}
