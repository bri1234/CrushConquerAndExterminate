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

using GameAi.AiBotArgon.BuildGoals;
using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameAi.BuildingPlacement.Opening;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Supply;

/// <summary>The place chosen for an outpost.</summary>
/// <param name="Anchor">The tile the mobile headquarters deploys on.</param>
/// <param name="SourceId">The oil source the outpost is built for.</param>
/// <param name="Source">The tile of that source.</param>
/// <param name="Sources">The usable sources within <see cref="OutpostPlanner.ClusterRadiusInTiles"/> of it.</param>
internal sealed record OutpostSite(Point Anchor, Guid SourceId, Point Source, int Sources);

/// <summary>Builds outposts: a mobile headquarters deployed next to remote oil sources, then a tower.</summary>
/// <remarks>
/// <para>
/// A building needs an own structure other than an extractor within five tiles, so the power station of a remote
/// source needs a headquarters near it. The supply manager asks for an outpost when the routes that keep their oil
/// for a while and the free sources within its route limit no longer reach the number of routes the strategy wants.
/// The planner then chooses the remote source with the most usable sources around it, the nearest first, away from
/// every known enemy structure and from every enemy start not known to be empty. No outpost is planned while the camp
/// is threatened, when lost or threatened routes would make the sources look short and the money is needed at home.
/// </para>
/// <para>
/// The mobile headquarters needs the vehicle factory at its highest level, as for <see cref="HeadquartersRebuild"/>.
/// The factory is upgraded one level at a time, then the vehicle is ordered, all in <see cref="BudgetClass.Economy"/>.
/// It deploys on the chosen anchor or next to it (<see cref="HeadquartersDeployment"/>); a plan whose vehicle has not
/// deployed 5 min after it was produced is dropped, and the vehicle serves the next plan, which avoids the sources
/// around the failed one. On MLTI_14 the vehicle turned back and forth at the camp's edge for 15 min, although the
/// path query found a way to the site. Once it stands, the supply
/// manager measures its routes from the outpost as well, and the outpost gets one tower next to its headquarters: a
/// long-range tower, or a guard or heavy tower once the camp has the four long-range towers the game allows.
/// A camp without any headquarters comes first: the plan is dropped, and the camp standard uses the vehicle.
/// </para>
/// <para>
/// From the plan until shortly after the deployment, the supply manager keeps the price of the outpost's first route
/// parts from the army (<see cref="IsAwaitingRoute"/>), and the tower waits until no route part is pending. With low
/// deposits, the army spent the last oil of a camp with a single source while the headquarters drove out, and the
/// tower ordered next took what came in after it; on 8 of 90 runs the outpost then stood without its extractor, and
/// the income stayed at zero.
/// </para>
/// </remarks>
/// <param name="camp">The faction's camp buildings.</param>
/// <param name="losses">The losses of the camp's buildings, which delay a lost outpost tower as well.</param>
internal sealed class OutpostPlanner(CampBuildingSet camp, LostBuildings losses)
{
    /// <summary>The number of outposts the planner builds at most.</summary>
    internal const int MaximumOutposts = 2;

    /// <summary>The radius around a source within which further sources count for its outpost.</summary>
    internal const int ClusterRadiusInTiles = 10;

    /// <summary>The distance from the camp's anchor beyond which a headquarters counts as an outpost.</summary>
    internal const int CampRadiusInTiles = 12;

    /// <summary>The distance from an outpost headquarters within which a tower protects it.</summary>
    internal const int TowerRadiusInTiles = 8;

    /// <summary>The smallest distance of an outpost source from an enemy structure or a possible enemy start.</summary>
    private const int EnemyDistanceInTiles = 30;

    /// <summary>The number of sources around an outpost source that count for its rank.</summary>
    private const int CountedSources = 3;

    /// <summary>The distances from the source within which the headquarters anchor is searched.</summary>
    private const int MinimumAnchorDistanceInTiles = 5;

    /// <summary>The largest distance of the headquarters anchor from the source.</summary>
    private const int MaximumAnchorDistanceInTiles = 8;

    /// <summary>The largest difference between the path costs of anchor and source from the camp: 15 tiles.</summary>
    /// <remarks>
    /// An anchor close to the source on the near side of a cliff is far from it by path. On MLTI_14 such an outpost
    /// stood 8 tiles from its source, and no tanker route from it reached the source within the route limit.
    /// </remarks>
    private const int MaximumAnchorPathDifference = 150;

    /// <summary>How long the mobile headquarters may take from its production to its deployment: five minutes.</summary>
    /// <remarks>
    /// The production itself has no limit: with a single route the game pays the vehicle for minutes after the army's
    /// older orders. In the first measurement, plans dropped after 10 min left a finished vehicle that nobody
    /// deployed.
    /// </remarks>
    private const int DeploymentTimeoutTicks = 5 * 60 * GameRules.TicksPerSecond;

    /// <summary>How long after its deployment an outpost still awaits its first route parts: two minutes.</summary>
    /// <remarks>The supply manager requests the mobile extractor a decision or two after the deployment.</remarks>
    private const int RouteWaitTicks = 2 * 60 * GameRules.TicksPerSecond;

    /// <summary>The deployment of the current mobile headquarters.</summary>
    private HeadquartersDeployment _deployment = new();

    /// <summary>The production request of the headquarters not yet carried out, or null.</summary>
    private ProductionRequest? _request;

    /// <summary>The tower request not yet carried out, or null.</summary>
    private ProductionRequest? _towerRequest;

    /// <summary>The reason last explained why no outpost can be built, or null.</summary>
    private string? _recordedImpossible;

    /// <summary>The tick the current plan first saw its mobile headquarters, or null before.</summary>
    private int? _vehicleTick;

    /// <summary>The sources of plans whose mobile headquarters did not get there in time.</summary>
    private readonly List<Point> _failedSources = [];

    /// <summary>The tick until which the outpost deployed last awaits its first route parts.</summary>
    private int _routeDeadlineTick = -1;

    /// <summary>Gets the site of the outpost under way, or null.</summary>
    internal OutpostSite? Site { get; private set; }

    /// <summary>Gets the headquarters of the standing outposts, ordered by identifier.</summary>
    internal IReadOnlyList<AiStructureObservation> Headquarters { get; private set; } = [];

    /// <summary>Finds the outpost a tile belongs to: the one whose headquarters is nearer than the camp's.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="campAnchor">The anchor of the camp's headquarters.</param>
    /// <returns>The outpost headquarters, or null when the tile belongs to the camp.</returns>
    internal AiStructureObservation? FindOutpost(Point tile, Point campAnchor) =>
        Headquarters
            .Select(headquarters => (Headquarters: headquarters,
                Distance: Distance(AiGeometry.GetTile(headquarters.Position), tile)))
            .Where(outpost => outpost.Distance < Distance(campAnchor, tile))
            .OrderBy(outpost => outpost.Distance)
            .ThenBy(outpost => outpost.Headquarters.Id)
            .Select(outpost => outpost.Headquarters)
            .FirstOrDefault();

    /// <summary>Checks whether an outpost is under way or has just deployed and still awaits its first route parts.</summary>
    /// <param name="tick">The current tick.</param>
    /// <returns>Whether the supply manager keeps the price of those route parts.</returns>
    internal bool IsAwaitingRoute(int tick) => Site is not null || tick < _routeDeadlineTick;

    /// <summary>Checks whether the outpost under way still waits for its mobile headquarters to be ordered.</summary>
    /// <remarks>
    /// Until then the supply manager keeps the vehicle's price as well; once ordered, the game holds what the order still
    /// needs. With low deposits, the army spent the income of a camp with a single source while the factory was raised
    /// to the vehicle's level, and the camp ran dry before the outpost's route parts were paid.
    /// </remarks>
    /// <param name="world">The world view of the decision.</param>
    /// <returns>Whether an outpost is planned and neither its vehicle nor an order for one exists.</returns>
    internal bool AwaitsHeadquartersOrder(AiWorldView world) =>
        Site is not null && OpeningInventory.Take(world, camp).MobileHeadquarters is null &&
        !world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product &&
            order.DefinitionId == camp.MobileHeadquartersDefinitionId);

    /// <summary>Gets what the next outpost costs: the factory levels still missing, its vehicle and its first route.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <returns>The price of the upgrades, the mobile headquarters, a mobile extractor and a power station.</returns>
    internal int Price(AiWorldView world)
    {
        ProductionDefinition vehicle = ProductionDefinitionCatalog.Get(camp.MobileHeadquartersDefinitionId);
        int missingLevels = Math.Max(0, vehicle.RequiredUpgradeLevel - (HighestFactory(world)?.UpgradeLevel ?? 0));
        return missingLevels * ProductionBudget.UpgradePrice(world) + ProductionBudget.Price(world, vehicle.DefinitionId) +
            ProductionBudget.Price(world, camp.MobileOilExtractorDefinitionId) +
            ProductionBudget.Price(world, camp.PowerStationDefinitionId);
    }

    /// <summary>Advances the outposts by one decision.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="client">The supply manager, which receives the command results.</param>
    /// <param name="site">The camp's headquarters site.</param>
    /// <param name="lacksSources">
    /// Whether the routes and free sources within the route limit fall short of the routes wanted, or null when the
    /// supply manager did not check this decision.
    /// </param>
    /// <param name="routePartsPending">Whether the supply manager still waits for route parts, which come first.</param>
    /// <param name="candidates">Free sources away from the camp and the outposts, with their safety.</param>
    internal void Update(DecisionContext context, IProductionOrderClient client, HeadquartersSite site,
        bool? lacksSources, bool routePartsPending,
        Func<IReadOnlyList<(AiOilPatchObservation Patch, OilPatchSafety Safety)>> candidates)
    {
        AiWorldView world = context.World;
        ProductionManager production = context.Manager<ProductionManager>();
        Headquarters = [.. world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == camp.HeadquartersDefinitionId &&
                structure.State is not (StructureState.Destroying or StructureState.Recycling) &&
                Distance(AiGeometry.GetTile(structure.Position), site.HeadquartersAnchor) > CampRadiusInTiles)
            .OrderBy(structure => structure.Id)];

        UpdateTower(context, client, production, routePartsPending);
        ProductionRequest? wanted = UpdateSite(context, site, lacksSources, candidates);
        if (_request is not null && _request != wanted)
        {
            production.Cancel(_request.Id);
        }

        _request = wanted;
        if (_request is not null)
        {
            production.Submit(_request, client);
        }
    }

    /// <summary>Forgets an accepted request, whose order the next decision sees.</summary>
    /// <param name="requestId">The attempted request.</param>
    /// <param name="result">The command result.</param>
    /// <returns>Whether the request was one of the planner's.</returns>
    internal bool OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (_request?.Id == requestId)
        {
            if (result.Accepted)
            {
                _request = null;
            }

            return true;
        }

        if (_towerRequest?.Id == requestId)
        {
            if (result.Accepted)
            {
                _towerRequest = null;
            }

            return true;
        }

        return false;
    }

    /// <summary>Chooses, keeps or drops the outpost site and returns the request that advances it.</summary>
    private ProductionRequest? UpdateSite(DecisionContext context, HeadquartersSite site, bool? lacksSources,
        Func<IReadOnlyList<(AiOilPatchObservation Patch, OilPatchSafety Safety)>> candidates)
    {
        AiWorldView world = context.World;
        if (Site is { } current)
        {
            AiStructureObservation? built = Headquarters.FirstOrDefault(headquarters =>
                Distance(AiGeometry.GetTile(headquarters.Position), current.Anchor) <= CampRadiusInTiles);
            if (built is not null)
            {
                Record(world, "OutpostBuilt", "the mobile headquarters deployed", built.Id, current);
                _routeDeadlineTick = context.CurrentTick + RouteWaitTicks;
                EndPlan();
                return null;
            }

            if (OpeningInventory.Take(world, camp).MobileHeadquarters is not null)
            {
                _vehicleTick ??= context.CurrentTick;
            }

            string? drop = HeadquartersRebuild.IsMissing(world, camp)
                ? "the camp has no headquarters, which comes first"
                : context.CurrentTick - _vehicleTick > DeploymentTimeoutTicks
                    ? "the mobile headquarters did not deploy in time"
                    : null;
            if (drop is not null)
            {
                Record(world, "DropOutpost", drop, null, current);
                if (_vehicleTick is not null)
                {
                    _failedSources.Add(current.Source);
                }

                EndPlan();
                return null;
            }

            return Advance(context, current);
        }

        if (lacksSources != true || Headquarters.Count >= MaximumOutposts ||
            Headquarters.Any(headquarters => headquarters.State != StructureState.Operational) ||
            context.Manager<StrategyManager>().Phase == GamePhase.Opening ||
            context.Manager<CampDefenseManager>().IsThreatened ||
            HeadquartersRebuild.IsMissing(world, camp))
        {
            return null;
        }

        if (FindImpossible(world) is { } impossible)
        {
            RecordImpossible(world, impossible);
            return null;
        }

        Site = FindSite(context, site, candidates(), out Dictionary<string, object?> rejected);
        if (Site is null)
        {
            RecordImpossible(world, "no safe remote source is reachable for a mobile headquarters", rejected);
            return null;
        }

        _recordedImpossible = null;
        Record(world, "PlanOutpost", "the routes and the free sources within the route limit fall short", null, Site);
        return Advance(context, Site);
    }

    /// <summary>Ends the current plan, built or dropped.</summary>
    private void EndPlan()
    {
        Site = null;
        _vehicleTick = null;
        _deployment = new HeadquartersDeployment();
    }

    /// <summary>Upgrades the factory, orders the mobile headquarters, or drives it to the site.</summary>
    /// <remarks>A mobile headquarters left over from a dropped plan serves the new one.</remarks>
    private ProductionRequest? Advance(DecisionContext context, OutpostSite site)
    {
        AiWorldView world = context.World;
        OpeningInventory inventory = OpeningInventory.Take(world, camp);
        if (inventory.MobileHeadquarters is not null)
        {
            _deployment.Update(world, context.Commands, camp, inventory, site.Anchor);
            return null;
        }

        bool isComing = world.OwnOrders.Any(order =>
            order.DefinitionId == camp.MobileHeadquartersDefinitionId && order.Kind == ProductionOrderKind.Product ||
            order.DefinitionId == camp.VehicleFactoryDefinitionId && order.Kind == ProductionOrderKind.BuildingUpgrade);
        if (isComing || FindImpossible(world) is not null)
        {
            return null;
        }

        AiStructureObservation factory = HighestFactory(world)!;
        ProductionDefinition vehicle = ProductionDefinitionCatalog.Get(camp.MobileHeadquartersDefinitionId);
        ProductionRequestKind kind = factory.UpgradeLevel < vehicle.RequiredUpgradeLevel
            ? ProductionRequestKind.Upgrade
            : ProductionRequestKind.Produce;
        if (_request is not null && _request.Kind == kind)
        {
            return _request;
        }

        return kind == ProductionRequestKind.Upgrade
            ? new ProductionRequest(Guid.NewGuid(), kind, camp.VehicleFactoryDefinitionId, TargetEntityId: factory.Id)
            : new ProductionRequest(Guid.NewGuid(), kind, camp.MobileHeadquartersDefinitionId);
    }

    /// <summary>Requests a tower next to an outpost headquarters that has none, once no route part is pending.</summary>
    private void UpdateTower(DecisionContext context, IProductionOrderClient client, ProductionManager production,
        bool routePartsPending)
    {
        AiWorldView world = context.World;
        int? tower = new[] { camp.LongRangeTowerDefinitionId, camp.GuardTowerDefinitionId, camp.HeavyTowerDefinitionId }
            .Where(definitionId => IsBelowCountLimit(world, definitionId))
            .Select(definitionId => (int?)definitionId)
            .FirstOrDefault();
        bool mayBuild = tower is int towerId && !losses.IsWaiting(towerId, context.CurrentTick);
        AiStructureObservation? unguarded = !mayBuild
            ? null
            : Headquarters.FirstOrDefault(headquarters => headquarters.State == StructureState.Operational &&
                !world.OwnStructureObservations.Any(structure => IsTower(structure.DefinitionId) &&
                    structure.State is not (StructureState.Destroying or StructureState.Recycling) &&
                    Distance(AiGeometry.GetTile(structure.Position), AiGeometry.GetTile(headquarters.Position)) <=
                    TowerRadiusInTiles));
        if (_towerRequest is not null &&
            (unguarded is null || _towerRequest.TargetEntityId != unguarded.Id || _towerRequest.DefinitionId != tower))
        {
            production.Cancel(_towerRequest.Id);
            _towerRequest = null;
        }

        if (unguarded is null)
        {
            return;
        }

        if (_towerRequest is null)
        {
            if (routePartsPending)
            {
                return;
            }

            _towerRequest = new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Build, tower!.Value,
                TargetEntityId: unguarded.Id);
            world.Decisions.Record(nameof(SupplyManager), "RequestOutpostTower", "the outpost has no tower",
                _towerRequest.Id, unguarded.Id, new Dictionary<string, object?>
                {
                    ["definitionId"] = tower,
                    ["headquarters"] = AiGeometry.GetTile(unguarded.Position),
                });
        }

        production.Submit(_towerRequest, client);
    }

    /// <summary>Gets why no mobile headquarters can be built now, or null when it can.</summary>
    private string? FindImpossible(AiWorldView world)
    {
        ProductionDefinition vehicle = ProductionDefinitionCatalog.Get(camp.MobileHeadquartersDefinitionId);
        AiStructureObservation? factory = HighestFactory(world);
        bool hasResearch = world.OwnStructureObservations.Any(structure =>
            structure.DefinitionId == camp.ResearchBuildingDefinitionId &&
            structure.State == StructureState.Operational);
        return factory is null ? "no vehicle factory stands to build a mobile headquarters"
            : vehicle.RequiredUpgradeLevel > world.MaximumTechnologyLevel
                ? "the match's technology limit is below the mobile headquarters' factory level"
            : factory.UpgradeLevel < vehicle.RequiredUpgradeLevel && !hasResearch
                ? "no research building stands to raise the vehicle factory to the mobile headquarters' level"
            : null;
    }

    /// <summary>Gets the operational vehicle factory with the highest level.</summary>
    private AiStructureObservation? HighestFactory(AiWorldView world) =>
        world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == camp.VehicleFactoryDefinitionId &&
                structure.State == StructureState.Operational)
            .OrderByDescending(structure => structure.UpgradeLevel)
            .ThenBy(structure => structure.Id)
            .FirstOrDefault();

    /// <summary>Chooses the remote source for the next outpost and the anchor of its headquarters.</summary>
    /// <remarks>
    /// A source within 20 tiles of an outpost belongs to that outpost. The supply manager measures its routes with the
    /// outposts of the previous decision, so in the decision an outpost became operational its own source still looked
    /// remote, and on MLTI_14 a second outpost was built for the same source.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="site">The camp's headquarters site.</param>
    /// <param name="candidates">Free sources away from the camp and the outposts, with their safety.</param>
    /// <param name="rejected">How many candidates each rule left out, for the explanation of a missing site.</param>
    /// <returns>The site, or null when no safe source is reachable.</returns>
    private OutpostSite? FindSite(DecisionContext context, HeadquartersSite site,
        IReadOnlyList<(AiOilPatchObservation Patch, OilPatchSafety Safety)> candidates,
        out Dictionary<string, object?> rejected)
    {
        AiWorldView world = context.World;
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        AiPathCostMap reach = ExistingCampBuildings.FindTrafficReach(spatial, camp.MobileHeadquartersDefinitionId,
            site.HeadquartersAnchor, skipEnclosedOrigins: true);
        Point[] dangers =
        [
            .. context.WorldModel.EnemyStructures.Select(structure => AiGeometry.GetTile(structure.Position)),
            .. context.WorldModel.EnemyStarts
                .Where(start => start.Status != StartPositionStatus.Empty)
                .Select(start => start.Tile),
        ];
        (AiOilPatchObservation Patch, Point Tile, int Cost)[] usable = [.. candidates
            .Where(candidate => !candidate.Safety.IsThreatened)
            .Select(candidate => (candidate.Patch, Tile: AiGeometry.GetTile(candidate.Patch.Position)))
            .Where(candidate => dangers.All(danger => Distance(candidate.Tile, danger) > EnemyDistanceInTiles) &&
                _failedSources.All(failed => Distance(candidate.Tile, failed) > ClusterRadiusInTiles) &&
                Headquarters.All(outpost => Distance(candidate.Tile, AiGeometry.GetTile(outpost.Position)) >
                    2 * ClusterRadiusInTiles))
            .Select(candidate => (candidate.Patch, candidate.Tile, Cost: reach.GetCost(candidate.Tile) ?? -1))
            .Where(candidate => candidate.Cost >= 0)];
        rejected = new Dictionary<string, object?>
        {
            ["candidates"] = candidates.Count,
            ["threatened"] = candidates.Count(candidate => candidate.Safety.IsThreatened),
            ["nearEnemy"] = candidates.Count(candidate => !candidate.Safety.IsThreatened &&
                dangers.Any(danger => Distance(AiGeometry.GetTile(candidate.Patch.Position), danger) <=
                    EnemyDistanceInTiles)),
            ["usable"] = usable.Length,
        };

        foreach (var candidate in usable
            .Select(candidate => (candidate.Patch, candidate.Tile, candidate.Cost,
                Sources: usable.Count(other => Distance(other.Tile, candidate.Tile) <= ClusterRadiusInTiles)))
            .OrderByDescending(candidate => Math.Min(candidate.Sources, CountedSources))
            .ThenBy(candidate => candidate.Cost)
            .ThenBy(candidate => candidate.Patch.Id))
        {
            if (FindAnchor(spatial, reach, candidate.Tile) is Point anchor)
            {
                return new OutpostSite(anchor, candidate.Patch.Id, candidate.Tile, candidate.Sources);
            }
        }

        return null;
    }

    /// <summary>Finds the anchor nearest the camp on which a headquarters could stand beside the source.</summary>
    /// <remarks>
    /// The anchor is planned without the construction range, which a deployed vehicle does not need; the deployment
    /// checks the site again and moves to a neighboring anchor when it has to. Its path cost from the camp differs from
    /// the source's by at most <see cref="MaximumAnchorPathDifference"/>, so that it stands on the source's side of
    /// any cliff.
    /// </remarks>
    /// <param name="spatial">The fog-free spatial queries of the decision.</param>
    /// <param name="reach">The path costs of the mobile headquarters from the camp.</param>
    /// <param name="source">The tile of the oil source.</param>
    /// <returns>The anchor, or null when none fits.</returns>
    private Point? FindAnchor(AiSpatialQueries spatial, AiPathCostMap reach, Point source)
    {
        if (reach.GetCost(source) is not int sourceCost)
        {
            return null;
        }

        Point? best = null;
        int bestCost = int.MaxValue;
        for (int y = source.Y - MaximumAnchorDistanceInTiles; y <= source.Y + MaximumAnchorDistanceInTiles; y++)
        {
            for (int x = source.X - MaximumAnchorDistanceInTiles; x <= source.X + MaximumAnchorDistanceInTiles; x++)
            {
                var anchor = new Point(x, y);
                if (x < 0 || y < 0 || Distance(anchor, source) < MinimumAnchorDistanceInTiles ||
                    reach.GetCost(anchor) is not int cost || cost >= bestCost ||
                    Math.Abs(cost - sourceCost) > MaximumAnchorPathDifference ||
                    !spatial.CanPlanBuilding(camp.HeadquartersDefinitionId,
                        CampSiteFinder.GetPosition(camp.HeadquartersDefinitionId, anchor)))
                {
                    continue;
                }

                best = anchor;
                bestCost = cost;
            }
        }

        return best;
    }

    /// <summary>Checks whether the player may own one more structure of a definition.</summary>
    /// <remarks>The game allows four of every building and tower, and one research and one weapons building.</remarks>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="definitionId">The building or tower.</param>
    /// <returns>Whether the count limit leaves room for one more.</returns>
    internal static bool IsBelowCountLimit(AiWorldView world, int definitionId) =>
        BuildingCountLimitPolicy.GetMaximumCount(definitionId) is not int maximum ||
        world.OwnStructureObservations.Count(structure => structure.DefinitionId == definitionId &&
            structure.State != StructureState.Recycling) < maximum;

    /// <summary>Checks whether a building is one of the faction's towers.</summary>
    private bool IsTower(int definitionId) =>
        definitionId == camp.GuardTowerDefinitionId || definitionId == camp.LongRangeTowerDefinitionId ||
        definitionId == camp.AntiAirTowerDefinitionId || definitionId == camp.HeavyTowerDefinitionId;

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    /// <summary>Explains a decision about an outpost site.</summary>
    private static void Record(AiWorldView world, string decision, string reason, Guid? targetId, OutpostSite site) =>
        world.Decisions.Record(nameof(SupplyManager), decision, reason, site.SourceId, targetId,
            new Dictionary<string, object?>
            {
                ["anchor"] = site.Anchor,
                ["source"] = site.Source,
                ["sources"] = site.Sources,
            });

    /// <summary>Explains why no outpost can be built, once per reason.</summary>
    private void RecordImpossible(AiWorldView world, string reason, Dictionary<string, object?>? values = null)
    {
        if (_recordedImpossible == reason)
        {
            return;
        }

        _recordedImpossible = reason;
        world.Decisions.Record(nameof(SupplyManager), "NoOutpost", reason, values: values);
    }
}
