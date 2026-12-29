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

using GameAi.AiBotHelium.Knowledge;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Requests building upgrades in priority order.</summary>
internal static class UpgradeRules
{
    /// <summary>Adds the upgrade orders of one decision.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    public static void AddOrders(OrderList orders, AiWorldView world, Situation situation, HeliumRoles roles)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);

        CampBuildingSet camp = roles.Camp;
        if (situation.CountOwn(camp.ResearchBuildingDefinitionId) == 0)
        {
            return;
        }

        HashSet<Guid> upgrading = world.OwnOrders
            .Where(order => order.Kind == ProductionOrderKind.BuildingUpgrade && order.TargetEntityId is not null)
            .Select(order => order.TargetEntityId!.Value)
            .ToHashSet();
        AiStructureObservation[] buildings = situation.OwnStructures.OrderBy(structure => structure.Id).ToArray();
        AiStructureObservation[] vehicleFactories = Of(buildings, camp.VehicleFactoryDefinitionId);
        int tankerLevel = ProductionDefinitionCatalog.Get(camp.TankerDefinitionId).RequiredUpgradeLevel;
        int highestLevel = world.MaximumTechnologyLevel;

        if (vehicleFactories.Length > 0 && vehicleFactories.Max(factory => factory.UpgradeLevel) < tankerLevel &&
            GetHighestLevel(camp.VehicleFactoryDefinitionId, highestLevel) >= tankerLevel)
        {
            if (vehicleFactories.FirstOrDefault(factory => !IsBusy(factory, upgrading)) is { } factory)
            {
                orders.AddUpgrade(75, factory.DefinitionId, factory.Id);
                return;
            }
        }
        else if (FindUpgradeable(Of(buildings, camp.PowerStationDefinitionId), upgrading, highestLevel) is { } powerStation)
        {
            orders.AddUpgrade(54, powerStation.DefinitionId, powerStation.Id);
            return;
        }

        AddFirst(orders, 53, Of(buildings, camp.WeaponsBuildingDefinitionId), upgrading, highestLevel);
        AddFirst(orders, 52, Of(buildings, camp.HeadquartersDefinitionId), upgrading, highestLevel);
        AddFirst(orders, 51, buildings.Where(building => building.DefinitionId == camp.VehicleFactoryDefinitionId ||
            building.DefinitionId == camp.InfantryFactoryDefinitionId), upgrading, highestLevel);
        AddFirst(orders, 50, buildings.Where(building =>
            BuildingDefinitionCatalog.Get(building.DefinitionId).Family == BuildingFamily.Tower), upgrading, highestLevel);
    }

    /// <summary>Asks for the upgrade of the first building of a category that can still rise.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="priority">The priority of the category.</param>
    /// <param name="buildings">The buildings of the category.</param>
    /// <param name="upgrading">The buildings whose upgrade runs.</param>
    /// <param name="highestLevel">The technology limit of the match.</param>
    private static void AddFirst(OrderList orders, int priority, IEnumerable<AiStructureObservation> buildings,
        HashSet<Guid> upgrading, int highestLevel)
    {
        if (FindUpgradeable(buildings, upgrading, highestLevel) is { } building)
        {
            orders.AddUpgrade(priority, building.DefinitionId, building.Id);
        }
    }

    /// <summary>Finds the first building that is not busy and lies below its highest level.</summary>
    /// <param name="buildings">The candidate buildings.</param>
    /// <param name="upgrading">The buildings whose upgrade runs.</param>
    /// <param name="highestLevel">The technology limit of the match.</param>
    /// <returns>The building, or null.</returns>
    private static AiStructureObservation? FindUpgradeable(IEnumerable<AiStructureObservation> buildings,
        HashSet<Guid> upgrading, int highestLevel) =>
        buildings.FirstOrDefault(building =>
            building.UpgradeLevel < GetHighestLevel(building.DefinitionId, highestLevel) && !IsBusy(building, upgrading));

    /// <summary>Gets the highest level available to a building type in this match.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="highestLevel">The technology limit of the match.</param>
    /// <returns>The technology limit for an upgradeable building, else zero.</returns>
    private static int GetHighestLevel(int definitionId, int highestLevel) =>
        UpgradeEffectResolver.IsUpgradeableBuilding(definitionId) ? highestLevel : 0;

    /// <summary>Gets whether a building cannot be upgraded now.</summary>
    /// <param name="building">The building.</param>
    /// <param name="upgrading">The buildings whose upgrade runs.</param>
    /// <returns>Whether it is not operational or already being upgraded.</returns>
    private static bool IsBusy(AiStructureObservation building, HashSet<Guid> upgrading) =>
        building.State != StructureState.Operational || upgrading.Contains(building.Id);

    /// <summary>Selects the buildings of one definition.</summary>
    /// <param name="buildings">The own buildings ordered by identifier.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The matching buildings.</returns>
    private static AiStructureObservation[] Of(AiStructureObservation[] buildings, int definitionId) =>
        buildings.Where(building => building.DefinitionId == definitionId).ToArray();
}
