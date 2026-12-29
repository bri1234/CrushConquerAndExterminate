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
using GameAi.AiBotArgon.Managers.Production;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Keeps the camp the opening built: every lost building and level is requested again.</summary>
/// <remarks>
/// <para>
/// The standard is a build goal plan like the opening's, in <see cref="BudgetClass.Rebuild"/>, and it starts when
/// the opening completes. Its goals are evaluated against the world, so a lost building, or a level lost with its
/// building, is requested again: the vehicle factory at level 2, the research building, the power station at level
/// 2, the weapons building at level 2, two long-range towers, one when the army comes first
/// (<see cref="StrategyManager.LongRangeTowers"/>), the infantry factory, and two repair bays, which need the
/// headquarters at level 1. The power stations themselves and the oil routes belong to the supply manager, the units
/// to the managers that own them.
/// </para>
/// <para>
/// A request is submitted only while its producer stands, so that a request that cannot be carried out keeps no
/// money from the lower classes. Every building comes from the headquarters; without one the standard asks only for
/// its replacement (<see cref="HeadquartersRebuild"/>).
/// </para>
/// <para>
/// After a building is lost, the standard waits before it asks for it again (<see cref="LostBuildings"/>). A tower at a
/// besieged entrance otherwise came back as a construction site every few seconds and was destroyed again, 215 times in
/// one match.
/// </para>
/// </remarks>
internal sealed class CampStandard : IProductionOrderClient
{
    private readonly CampBuildingSet _camp;
    private readonly BuildGoalRunner _goals;
    private readonly HeadquartersRebuild _headquarters;

    /// <summary>The own structures lost recently, shared with the opening.</summary>
    private readonly LostBuildings _losses;

    /// <summary>The repair bays the camp keeps.</summary>
    internal const int RepairBays = 2;

    /// <summary>The request most recently submitted to production, if any.</summary>
    private ProductionRequest? _submitted;

    /// <summary>Defines the standard of one faction.</summary>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="losses">The own structures lost recently, shared with the opening.</param>
    /// <param name="longRangeTowers">The long-range towers the standard keeps.</param>
    internal CampStandard(CampBuildingSet camp, LostBuildings losses, int longRangeTowers = 2)
    {
        _camp = camp;
        _losses = losses;
        _headquarters = new HeadquartersRebuild(camp);

        var plan = new BuildGoalPlan(BudgetClass.Rebuild);
        BuildGoal vehicleFactory = plan.Build(camp.VehicleFactoryDefinitionId);
        BuildGoal research = plan.Build(camp.ResearchBuildingDefinitionId);
        plan.Upgrade(camp.VehicleFactoryDefinitionId, 2).After(vehicleFactory.Operational, research.Operational);
        plan.Upgrade(camp.PowerStationDefinitionId, 2).After(research.Operational);
        BuildGoal weapons = plan.Build(camp.WeaponsBuildingDefinitionId);
        BuildGoal weaponsUpgrade = plan.Upgrade(camp.WeaponsBuildingDefinitionId, 2)
            .After(weapons.Operational, research.Operational);
        plan.Build(camp.LongRangeTowerDefinitionId, longRangeTowers).After(weaponsUpgrade.Completed);
        plan.Build(camp.InfantryFactoryDefinitionId);

        // The repair bays are new after the opening; they need the first headquarters level. One bay repairs a vehicle
        // in about 25 s, so after a battle the fifth vehicle in its queue waited more than 2 min.
        int repairBayLevel = ProductionDefinitionCatalog.Get(camp.RepairBayDefinitionId).RequiredUpgradeLevel;
        BuildGoal headquartersUpgrade = plan.Upgrade(camp.HeadquartersDefinitionId, repairBayLevel)
            .After(research.Operational);
        plan.Build(camp.RepairBayDefinitionId, RepairBays).After(headquartersUpgrade.Completed);
        _goals = new BuildGoalRunner(plan);
    }

    /// <summary>Gets the buildings the standard keeps.</summary>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>The definitions whose lost buildings the standard requests again.</returns>
    internal static int[] KeptBuildings(CampBuildingSet camp) =>
    [
        camp.VehicleFactoryDefinitionId, camp.ResearchBuildingDefinitionId, camp.WeaponsBuildingDefinitionId,
        camp.LongRangeTowerDefinitionId, camp.InfantryFactoryDefinitionId, camp.RepairBayDefinitionId,
    ];

    /// <summary>Gets the request of the standard waiting for its command, or null.</summary>
    internal ProductionRequest? PendingRequest => _submitted;

    /// <summary>Requests the first missing part of the standard.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="headquartersAnchor">The anchor of the opening's headquarters.</param>
    internal void Update(DecisionContext context, Point headquartersAnchor)
    {
        AiWorldView world = context.World;
        _losses.Update(context);
        ProductionRequest? request = HeadquartersRebuild.IsMissing(world, _camp)
            ? _headquarters.Update(context, headquartersAnchor)
            : _goals.Decide(world);
        if (request is not null &&
            (!CanCarryOut(world, request) || _losses.IsWaiting(request.DefinitionId, world.CurrentTick)))
        {
            request = null;
        }

        ProductionManager production = context.Manager<ProductionManager>();
        if (_submitted is { } previous && previous.Id != request?.Id)
        {
            production.Cancel(previous.Id);
        }

        if (request is not null)
        {
            if (request.Id != _submitted?.Id)
            {
                world.Decisions.Record(nameof(StrategyManager), "RequestRebuild",
                    "a building or level of the camp standard is missing", request.Id, request.TargetEntityId,
                    new Dictionary<string, object?>
                    {
                        ["kind"] = request.Kind.ToString(),
                        ["definitionId"] = request.DefinitionId,
                    });
            }

            production.Submit(request, this);
        }

        _submitted = request;
    }

    /// <summary>Checks whether the producer of a request stands.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="request">The request.</param>
    /// <returns>Whether a research building stands for an upgrade, or an eligible producer for anything else.</returns>
    private static bool CanCarryOut(AiWorldView world, ProductionRequest request) =>
        request.Kind == ProductionRequestKind.Upgrade
            ? world.OwnStructureObservations.Any(structure =>
                UpgradeEffectResolver.IsResearchBuilding(structure.DefinitionId) &&
                structure.State == StructureState.Operational)
            : world.FindProducers(request.DefinitionId).Count > 0;

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        _goals.ReportCommandResult(requestId, result);
        _headquarters.OnCommandResult(requestId, result);
    }
}
