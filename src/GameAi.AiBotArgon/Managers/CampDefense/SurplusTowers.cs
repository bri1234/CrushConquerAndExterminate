/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Base;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Builds towers on the free planned tower sites from resources that the camp needs for nothing else.</summary>
/// <remarks>
/// The opening builds two towers, while the base plans sites for a tower at every camp entrance and on the cliffs.
/// Once the opening is complete, money that nothing of a higher <see cref="BudgetClass"/> needs piles up, so it fills
/// these sites one tower at a time (<see cref="BudgetClass.Surplus"/>). A tower needs no post and no orders, and it
/// counts against every threat of its area. Once enemy aircraft were seen, the next towers defend against air until
/// <see cref="AntiAirTowers"/> stand; the technology raises the weapons building to their level.
/// </remarks>
internal sealed class SurplusTowers : IProductionOrderClient
{
    /// <summary>The anti-air towers wanted once enemy aircraft were seen.</summary>
    internal const int AntiAirTowers = 2;

    /// <summary>The tower request not yet carried out, or null.</summary>
    private ProductionRequest? _pendingRequest;

    /// <summary>The request the game accepted, before its order appears among the observations.</summary>
    private Guid? _acceptedRequestId;

    /// <summary>Requests the next tower while resources are left over, and withdraws the request otherwise.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="hasSurplus">Whether the opening is complete and money is left over without a threat.</param>
    internal void Update(DecisionContext context, CampBuildingSet camp, bool hasSurplus)
    {
        ProductionManager production = context.Manager<ProductionManager>();
        if (_acceptedRequestId is Guid accepted && _pendingRequest?.Id == accepted)
        {
            // The accepted order shows up a few ticks later; until then a new request would build a second tower.
            _pendingRequest = null;
            _acceptedRequestId = null;
            return;
        }

        int tower = WantedTower(context, camp);
        bool wanted = hasSurplus && !IsTowerComing(context.World) && context.World.CanStart(tower) &&
            context.Manager<BaseManager>().HasFreeTowerSite(context, tower);
        if (_pendingRequest is not null && (!wanted || _pendingRequest.DefinitionId != tower))
        {
            production.Cancel(_pendingRequest.Id);
            _pendingRequest = null;
        }

        if (!wanted)
        {
            return;
        }

        if (_pendingRequest is null)
        {
            _pendingRequest = new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Build, tower,
                Class: BudgetClass.Surplus);
            context.World.Decisions.Record(nameof(CampDefenseManager), "RequestTower",
                "resources are left over and a planned tower site is free", _pendingRequest.Id,
                values: new Dictionary<string, object?>
                {
                    ["definitionId"] = tower,
                });
        }

        production.Submit(_pendingRequest, this);
    }

    /// <summary>Chooses the tower the free sites get next.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>An anti-air tower once enemy aircraft were seen and fewer than <see cref="AntiAirTowers"/> stand,
    /// otherwise a long-range tower.</returns>
    internal static int WantedTower(DecisionContext context, CampBuildingSet camp)
    {
        bool hasSeenAircraft = context.WorldModel.EnemyUnitTypes.Any(type =>
            type.Kind == ProductionProductKind.Aircraft);
        int antiAirTowers = context.World.OwnStructureObservations.Count(structure =>
            structure.DefinitionId == camp.AntiAirTowerDefinitionId &&
            structure.State is not (StructureState.Destroying or StructureState.Recycling));
        return hasSeenAircraft && antiAirTowers < AntiAirTowers
            ? camp.AntiAirTowerDefinitionId
            : camp.LongRangeTowerDefinitionId;
    }

    /// <summary>Recognizes an accepted tower order before it appears among the observations.</summary>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (result.Accepted && _pendingRequest?.Id == requestId)
        {
            _acceptedRequestId = requestId;
        }
    }

    /// <summary>Checks whether a tower is ordered or under construction.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <returns>Whether a tower is coming.</returns>
    private static bool IsTowerComing(AiWorldView world) =>
        world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product && IsTower(order.DefinitionId)) ||
        world.OwnStructureObservations.Any(structure =>
            IsTower(structure.DefinitionId) &&
            structure.State != StructureState.Operational &&
            structure.State is not (StructureState.Destroying or StructureState.Recycling));

    /// <summary>Checks whether a definition is a tower.</summary>
    /// <param name="definitionId">The definition.</param>
    /// <returns>Whether it is a building of the tower family.</returns>
    private static bool IsTower(int definitionId) =>
        BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? building) &&
        building.Family == BuildingFamily.Tower;
}
