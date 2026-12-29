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
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Strategy;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Supply;

/// <summary>Determines the next route component and the resources to reserve.</summary>
internal sealed class SupplyProductionPlanner(
    IProductionOrderClient client, TankerAssignmentPlanner assignments, Func<Point, AiStructureObservation?> findOutpost)
{
    private ProductionRequest? _pendingRequest;
    private Guid? _acceptedRequestId;

    /// <summary>Gets the definition still waiting for acceptance.</summary>
    internal int? PendingDefinitionId => _pendingRequest?.DefinitionId;

    /// <summary>Tracks the source from ordering through mobile deployment.</summary>
    internal Guid? ExtractorDestination { get; set; }

    /// <summary>Gets the combined cost of the request and its reserved station.</summary>
    internal int ReservedResources { get; private set; }

    /// <summary>Gets whether another manager must wait for route parts.</summary>
    internal bool HasPendingRouteParts { get; private set; } = true;

    /// <summary>Gets whether an outpost is waiting for its first route.</summary>
    internal bool IsOutpostUnderWay { get; private set; }

    /// <summary>Submits the chosen order and reserves the remaining route budget.</summary>
    internal void Update(DecisionContext context, CampBuildingSet camp, IReadOnlyList<OilRoute> routes,
        IReadOnlyList<AiStructureObservation> stations, IReadOnlyList<AiMobileObservation> usableTankers,
        (AiOilPatchObservation Patch, int? Cost)? expansion, bool reassignedTanker, bool mobileComing,
        int suppliedRoutes, OutpostPlanner? outposts)
    {
        // The opening decides before the supply, so its request for a lost power station is already pending here; both
        // were carried out in the same decision.
        bool stationComing = SupplyProductionPlanner.IsPowerStationComing(context.World, camp) ||
            context.Manager<ProductionManager>().IsBuildRequested(camp.PowerStationDefinitionId, client);
        (ProductionRequest? wanted, string reason) = reassignedTanker
            ? (null, "a tanker was reassigned instead")
            : ChooseProduction(context, camp, routes, stations, usableTankers, expansion?.Patch, stationComing,
                mobileComing ? ExtractorDestination : null);

        // A power station lost again and again stands where the enemy is; it waits as the camp's buildings do.
        LostBuildings losses = context.Manager<OpeningManager>().LostBuildings;
        losses.Update(context);
        if (wanted is { Kind: ProductionRequestKind.Build } && losses.IsWaiting(wanted.DefinitionId, context.CurrentTick))
        {
            (wanted, reason) = (null, "the building was lost recently and waits before it is built again");
        }

        if (wanted is { Kind: ProductionRequestKind.Build } && wanted.DefinitionId == camp.PowerStationDefinitionId &&
            !OutpostPlanner.IsBelowCountLimit(context.World, wanted.DefinitionId))
        {
            RecycleSpareStation(context, routes, stations);
        }

        // Without a delivering route the income has stopped, so its parts come before everything else.
        BudgetClass budgetClass = suppliedRoutes == 0 ? BudgetClass.Emergency : BudgetClass.Economy;
        UpdateRequest(context, camp, wanted is null ? null : wanted with { Class = budgetClass }, reason, expansion);

        bool needsStation = mobileComing && !stationComing &&
            _pendingRequest?.DefinitionId != camp.PowerStationDefinitionId &&
            (ExtractorDestination is Guid destination
                ? NeedsStation(context.World, routes, stations, destination)
                : stations.Count <= routes.Count);
        IsOutpostUnderWay = outposts?.IsAwaitingRoute(context.CurrentTick) == true;
        int stationReserve = ReserveForRoute(context.World, camp, needsStation,
            mobileComing, IsOutpostUnderWay ? outposts : null, _pendingRequest);

        context.Manager<ProductionManager>().Reserve(client, budgetClass, stationReserve);
        ReservedResources = (_pendingRequest is { } pending ? ProductionBudget.Price(context.World, pending) : 0) + stationReserve;
        HasPendingRouteParts = ReservedResources > 0 || context.World.OwnOrders.Any(order =>
            order.Kind == ProductionOrderKind.Product &&
            (order.DefinitionId == camp.MobileOilExtractorDefinitionId || order.DefinitionId == camp.TankerDefinitionId));
    }

    /// <summary>Recycles a power station that no route uses, to make room for a new route's station.</summary>
    /// <remarks>
    /// The game allows four power stations. A route whose source ran dry leaves its station behind, and a route at an
    /// outpost needs a station of its own there, so the spare one makes room.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="routes">The routes of the active extractors.</param>
    /// <param name="stations">The operational power stations.</param>
    private static void RecycleSpareStation(DecisionContext context, IReadOnlyList<OilRoute> routes,
        IReadOnlyList<AiStructureObservation> stations)
    {
        if (stations.FirstOrDefault(station => routes.All(route => route.PowerStation?.Id != station.Id)) is not
            { } spare)
        {
            return;
        }

        context.Commands.RecycleBuilding(spare.Id);
        context.World.Decisions.Record(nameof(SupplyManager), "RecycleStation",
            "no route uses the power station, and a new route needs one beyond the game's limit", spare.Id,
            values: new Dictionary<string, object?> { ["tile"] = AiGeometry.GetTile(spare.Position) });
    }

    /// <summary>Keeps an accepted order until the next decision sees its effects.</summary>
    internal void OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (result.Accepted && _pendingRequest?.Id == requestId)
        {
            _acceptedRequestId = requestId;
        }
    }

    /// <summary>Keeps a request stable until accepted and cancels it when its need vanishes.</summary>
    private void UpdateRequest(DecisionContext context, CampBuildingSet camp, ProductionRequest? wanted, string reason,
        (AiOilPatchObservation Patch, int? Cost)? expansion)
    {
        ProductionManager production = context.Manager<ProductionManager>();
        if (_acceptedRequestId is Guid accepted && _pendingRequest?.Id == accepted)
        {
            _pendingRequest = null;
            _acceptedRequestId = null;
            return;
        }

        if (_pendingRequest is not null && (wanted is null ||
            _pendingRequest.Kind != wanted.Kind ||
            _pendingRequest.DefinitionId != wanted.DefinitionId ||
            _pendingRequest.TargetEntityId != wanted.TargetEntityId ||
            _pendingRequest.Class != wanted.Class))
        {
            production.Cancel(_pendingRequest.Id);
            _pendingRequest = null;
        }

        if (wanted is not null)
        {
            if (_pendingRequest is null)
            {
                _pendingRequest = wanted;
                if (wanted.DefinitionId == camp.MobileOilExtractorDefinitionId)
                {
                    ExtractorDestination = expansion?.Patch.Id;
                }

                RecordRequest(context.World, camp, wanted, reason, expansion);
            }

            production.Submit(_pendingRequest, client);
        }
    }

    /// <summary>Explains a new production request of the supply manager.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="camp">The faction building set.</param>
    /// <param name="request">The new request.</param>
    /// <param name="reason">Why the request was made.</param>
    /// <param name="expansion">The expansion source at the time, which justifies a mobile extractor.</param>
    private static void RecordRequest(AiWorldView world, CampBuildingSet camp, ProductionRequest request, string reason,
        (AiOilPatchObservation Patch, int? Cost)? expansion)
    {
        bool isExtractor = request.DefinitionId == camp.MobileOilExtractorDefinitionId;
        world.Decisions.Record(nameof(SupplyManager), "RequestProduction", reason, request.Id, request.TargetEntityId,
            new Dictionary<string, object?>
            {
                ["kind"] = request.Kind.ToString(),
                ["definitionId"] = request.DefinitionId,
                ["class"] = request.Class.ToString(),
                ["expansionSourceId"] = isExtractor ? expansion?.Patch.Id : null,
                ["expansionSource"] = isExtractor && expansion is { } source
                    ? AiGeometry.GetTile(source.Patch.Position)
                    : null,
                ["expansionTankerRouteCost"] = isExtractor ? expansion?.Cost : null,
            });
    }

    /// <summary>Checks whether the source a mobile extractor heads for needs a power station of its own.</summary>
    /// <remarks>
    /// In the camp, a station that no route uses serves the new route, wherever it stands. At an outpost, only a free
    /// station of the same outpost does, because a camp station would send the tankers across the map.
    /// </remarks>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="routes">The routes of the active extractors.</param>
    /// <param name="stations">The operational power stations.</param>
    /// <param name="destination">The source the mobile extractor heads for.</param>
    /// <returns>Whether a power station should be ordered for it.</returns>
    private bool NeedsStation(AiWorldView world, IReadOnlyList<OilRoute> routes,
        IReadOnlyList<AiStructureObservation> stations, Guid destination)
    {
        AiStructureObservation[] free = [.. stations.Where(station =>
            routes.All(route => route.PowerStation?.Id != station.Id))];
        AiOilPatchObservation? source = PlacementMapSnapshot.Create(world, ignoreFogOfWar: true).OilPatches
            .FirstOrDefault(patch => patch.Id == destination);
        AiStructureObservation? outpost = source is null ? null : findOutpost(AiGeometry.GetTile(source.Position));
        return outpost is null
            ? free.Length == 0
            : !free.Any(station => findOutpost(AiGeometry.GetTile(station.Position))?.Id == outpost.Id);
    }

    /// <summary>Chooses one missing route component without duplicating a running game order.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="routes">The routes of the active extractors.</param>
    /// <param name="stations">The operational power stations.</param>
    /// <param name="tankers">The own tankers that may still be sent to another route.</param>
    /// <param name="expansionSource">The source a new route would use, or null when no expansion is wanted.</param>
    /// <param name="stationComing">Whether a power station is ordered or under construction.</param>
    /// <param name="extractorDestination">The source a coming mobile extractor deploys on, or null.</param>
    /// <returns>The request, or null when nothing is missing, and the reason.</returns>
    private (ProductionRequest? Request, string Reason) ChooseProduction(DecisionContext context,
        CampBuildingSet camp, IReadOnlyList<OilRoute> routes, IReadOnlyList<AiStructureObservation> stations,
        IReadOnlyList<AiMobileObservation> tankers, AiOilPatchObservation? expansionSource, bool stationComing,
        Guid? extractorDestination)
    {
        AiWorldView world = context.World;
        OilRoute? unpaired = routes.FirstOrDefault(route => route.PowerStation is null);
        if (unpaired is not null || stations.Count == 0)
        {
            if (!stationComing)
            {
                return (new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Build,
                        camp.PowerStationDefinitionId, TargetEntityId: unpaired?.Extractor.Id),
                    unpaired is null ? "no operational power station" : "an extractor route has no power station");
            }

            return (null, "a power station is already coming");
        }

        // The extractor's station is built while the extractor is produced and drives, not after it deployed.
        if (extractorDestination is Guid destination && !stationComing &&
            NeedsStation(context.World, routes, stations, destination))
        {
            return (new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Build,
                    camp.PowerStationDefinitionId, TargetEntityId: destination),
                "a mobile extractor is coming and no power station is free for it");
        }

        if (routes.Any(assignments.IsNeedy))
        {
            if (tankers.Any(tanker => TankerAssignmentPlanner.IsSpare(tanker, routes)))
            {
                return (null, "a spare tanker moves once it is empty");
            }

            return world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product &&
                order.DefinitionId == camp.TankerDefinitionId)
                    ? (null, "a tanker is already in production")
                    : (new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Produce, camp.TankerDefinitionId),
                        "a route has fewer tankers than desired");
        }

        int desiredRoutes = context.Manager<StrategyManager>().DesiredOilRoutes;
        bool mobileComing = HasExtractorInProgress(world, camp);
        return routes.Count < desiredRoutes && expansionSource is not null && !mobileComing
            ? (new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Produce,
                camp.MobileOilExtractorDefinitionId), "fewer routes than desired and an expansion source exists")
            : (null, "the supply is complete");
    }

    /// <summary>Checks whether a power station is ordered or under construction.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>Whether a power station is coming.</returns>
    private static bool IsPowerStationComing(AiWorldView world, CampBuildingSet camp) =>
        world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product &&
            order.DefinitionId == camp.PowerStationDefinitionId) ||
        world.OwnStructureObservations.Any(structure =>
            structure.DefinitionId == camp.PowerStationDefinitionId &&
            structure.State != StructureState.Operational &&
            structure.State is not (StructureState.Destroying or StructureState.Recycling));

    /// <summary>Counts an extractor from its production order through its deployment transformation.</summary>
    internal static bool HasExtractorInProgress(AiWorldView world, CampBuildingSet camp) =>
        world.OwnUnitObservations.Any(unit =>
            AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId)) ||
        world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product &&
            order.DefinitionId == camp.MobileOilExtractorDefinitionId) ||
        world.OwnStructureObservations.Any(structure =>
            structure.DefinitionId == camp.OilExtractorDefinitionId &&
            structure.State == StructureState.Transforming);


    /// <summary>Reserves the missing station and any route components still needed by an outpost.</summary>
    private static int ReserveForRoute(AiWorldView world, CampBuildingSet camp, bool needsStation,
        bool mobileComing, OutpostPlanner? pendingOutpost, ProductionRequest? request)
    {
        int stationPrice = ProductionBudget.Price(world, camp.PowerStationDefinitionId);
        if (mobileComing || pendingOutpost is null)
        {
            return needsStation ? stationPrice : 0;
        }

        int extractor = request?.DefinitionId == camp.MobileOilExtractorDefinitionId
            ? 0 : ProductionBudget.Price(world, camp.MobileOilExtractorDefinitionId);
        int headquarters = pendingOutpost.AwaitsHeadquartersOrder(world)
            ? ProductionBudget.Price(world, camp.MobileHeadquartersDefinitionId) : 0;
        return stationPrice + extractor + headquarters;
    }
}
