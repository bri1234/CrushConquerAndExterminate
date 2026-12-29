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

using GameAi.AiBotArgon.Managers.Production;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Opening;
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Replaces a lost headquarters with a mobile headquarters from the vehicle factory.</summary>
/// <param name="camp">The faction's camp buildings.</param>
internal sealed class HeadquartersRebuild(CampBuildingSet camp)
{
    /// <summary>The deployment of the current mobile headquarters.</summary>
    private HeadquartersDeployment _deployment = new();

    /// <summary>The request not yet carried out, or null.</summary>
    private ProductionRequest? _request;

    /// <summary>The reason last explained why the headquarters cannot be replaced, or null.</summary>
    private string? _recordedImpossible;

    /// <summary>Checks whether neither a headquarters nor a mobile one exists.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <returns>Whether the headquarters is missing; a mobile headquarters on its way does not count as present.</returns>
    internal static bool IsMissing(AiWorldView world, CampBuildingSet camp) =>
        !world.OwnStructureObservations.Any(structure => structure.DefinitionId == camp.HeadquartersDefinitionId &&
            structure.State is not (StructureState.Destroying or StructureState.Recycling));

    /// <summary>Advances the replacement by one decision.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="anchor">The anchor of the opening's headquarters.</param>
    /// <returns>The request to submit, or null while the replacement waits or deploys.</returns>
    internal ProductionRequest? Update(DecisionContext context, Point anchor)
    {
        AiWorldView world = context.World;
        OpeningInventory inventory = OpeningInventory.Take(world, camp);
        if (inventory.MobileHeadquarters is not null)
        {
            _request = null;
            _deployment.Update(world, context.Commands, camp, inventory, anchor);
            return null;
        }

        _deployment = new HeadquartersDeployment();
        ProductionDefinition vehicle = ProductionDefinitionCatalog.Get(camp.MobileHeadquartersDefinitionId);
        bool isComing = world.OwnOrders.Any(order =>
            order.DefinitionId == camp.MobileHeadquartersDefinitionId && order.Kind == ProductionOrderKind.Product ||
            order.DefinitionId == camp.VehicleFactoryDefinitionId && order.Kind == ProductionOrderKind.BuildingUpgrade);
        AiStructureObservation? factory = world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == camp.VehicleFactoryDefinitionId &&
                structure.State == StructureState.Operational)
            .OrderByDescending(structure => structure.UpgradeLevel)
            .ThenBy(structure => structure.Id)
            .FirstOrDefault();
        bool hasResearch = world.OwnStructureObservations.Any(structure =>
            structure.DefinitionId == camp.ResearchBuildingDefinitionId &&
            structure.State == StructureState.Operational);
        string? impossible = factory is null ? "no vehicle factory stands to build a mobile headquarters"
            : vehicle.RequiredUpgradeLevel > world.MaximumTechnologyLevel
                ? "the match's technology limit is below the mobile headquarters' factory level"
            : factory.UpgradeLevel < vehicle.RequiredUpgradeLevel && !hasResearch
                ? "no research building stands to raise the vehicle factory to the mobile headquarters' level"
            : null;
        if (impossible is not null)
        {
            RecordImpossible(world, impossible);
            _request = null;
            return null;
        }

        if (isComing)
        {
            return null;
        }

        ProductionRequestKind kind = factory!.UpgradeLevel < vehicle.RequiredUpgradeLevel
            ? ProductionRequestKind.Upgrade
            : ProductionRequestKind.Produce;
        if (_request is null || _request.Kind != kind)
        {
            _request = kind == ProductionRequestKind.Upgrade
                ? new ProductionRequest(Guid.NewGuid(), kind, camp.VehicleFactoryDefinitionId,
                    Class: BudgetClass.Rebuild, TargetEntityId: factory.Id)
                : new ProductionRequest(Guid.NewGuid(), kind, camp.MobileHeadquartersDefinitionId,
                    Class: BudgetClass.Rebuild);
        }

        return _request;
    }

    /// <summary>Forgets an accepted request, whose order the next decision sees.</summary>
    /// <param name="requestId">The attempted request.</param>
    /// <param name="result">The command result.</param>
    internal void OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (result.Accepted && _request?.Id == requestId)
        {
            _request = null;
        }
    }

    /// <summary>Explains why the headquarters cannot be replaced, once per reason.</summary>
    private void RecordImpossible(AiWorldView world, string reason)
    {
        if (_recordedImpossible == reason)
        {
            return;
        }

        _recordedImpossible = reason;
        world.Decisions.Record(nameof(StrategyManager), "HeadquartersLost", reason);
    }
}
