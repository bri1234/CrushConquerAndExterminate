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

using GameAi.AiBotHelium.Economy;
using GameAi.AiBotHelium.Knowledge;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Requests buildings, technicians and mobile extractors in priority order.</summary>
internal static class BuildingRules
{
    /// <summary>The number of passive income buildings of one type at most.</summary>
    public const int MaximumPassiveIncomeBuildings = 4;

    /// <summary>The number of towers of one type at most.</summary>
    public const int MaximumTowers = 4;

    /// <summary>The resources a further factory needs at least.</summary>
    public const int FurtherFactoryResources = 5001;

    /// <summary>Adds the building orders of one decision.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="oil">The oil chain of the decision.</param>
    /// <param name="home">The threat at home of the decision.</param>
    public static void AddOrders(OrderList orders, AiWorldView world, Situation situation, HeliumRoles roles,
        OilSupply oil, HomeDefense home)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(oil);
        ArgumentNullException.ThrowIfNull(home);

        CampBuildingSet camp = roles.Camp;
        bool hasHeadquarters = situation.CountOwn(camp.HeadquartersDefinitionId) > 0;
        if (hasHeadquarters)
        {
            if (situation.CountOwn(camp.InfantryFactoryDefinitionId) == 0)
            {
                orders.AddBuilding(80, camp.InfantryFactoryDefinitionId);
            }
            else if (situation.CountOwn(camp.VehicleFactoryDefinitionId) == 0)
            {
                orders.AddBuilding(80, camp.VehicleFactoryDefinitionId);
            }
            else if (situation.CountOwn(camp.ResearchBuildingDefinitionId) == 0)
            {
                orders.AddBuilding(79, camp.ResearchBuildingDefinitionId);
            }

            AddPassiveIncome(orders, world, situation, roles);
        }

        if (oil.IncomeValue < 2)
        {
            return;
        }

        if (situation.CountOwn(camp.TechnicianDefinitionId) < home.TechnicianTarget)
        {
            orders.AddUnit(60, camp.TechnicianDefinitionId);
        }

        if (!hasHeadquarters)
        {
            orders.AddBuilding(80, camp.HeadquartersDefinitionId);
            return;
        }

        if (situation.CountOwn(camp.WeaponsBuildingDefinitionId) == 0)
        {
            orders.AddBuilding(80, camp.WeaponsBuildingDefinitionId);
        }

        if (oil.WaitingExtractor is null && oil.ExtractorCount < OilSupply.MaximumExtractors &&
            oil.MobileExtractorCount == 0 && oil.HasReachableOil)
        {
            orders.AddUnit(15, roles.MobileOilExtractorDefinitionId);
        }

        AddTower(orders, world, situation, roles);
        AddFurtherFactory(orders, situation, roles, oil);
    }

    /// <summary>Asks for the advanced passive income building, else for the simple one.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    private static void AddPassiveIncome(OrderList orders, AiWorldView world, Situation situation, HeliumRoles roles)
    {
        if (roles.AdvancedPassiveIncomeDefinitionId is int advanced && IsUnlocked(world, advanced) &&
            situation.CountOwn(advanced) < MaximumPassiveIncomeBuildings)
        {
            orders.AddBuilding(22, advanced);
        }
        else if (roles.SimplePassiveIncomeDefinitionId is int simple && IsUnlocked(world, simple) &&
                 situation.CountOwn(simple) < MaximumPassiveIncomeBuildings)
        {
            orders.AddBuilding(22, simple);
        }
    }

    /// <summary>Asks for an anti-air tower against enemy aircraft, else for the strongest unlocked tower.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    private static void AddTower(OrderList orders, AiWorldView world, Situation situation, HeliumRoles roles)
    {
        CampBuildingSet camp = roles.Camp;
        int antiAirTowers = situation.CountOwn(camp.AntiAirTowerDefinitionId);
        if (antiAirTowers < situation.EnemyAircraftCount && antiAirTowers < MaximumTowers &&
            IsUnlocked(world, camp.AntiAirTowerDefinitionId))
        {
            orders.AddBuilding(23, camp.AntiAirTowerDefinitionId);
            return;
        }

        int[] towers = [camp.HeavyTowerDefinitionId, camp.LongRangeTowerDefinitionId, camp.GuardTowerDefinitionId];
        foreach (int tower in towers)
        {
            if (situation.CountOwn(tower) < MaximumTowers && IsUnlocked(world, tower))
            {
                orders.AddBuilding(21, tower);
                return;
            }
        }
    }

    /// <summary>Asks for a further factory of the rarer kind when the income allows it.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="oil">The oil chain of the decision.</param>
    private static void AddFurtherFactory(OrderList orders, Situation situation, HeliumRoles roles, OilSupply oil)
    {
        if (oil.IncomeValue < 3 || situation.Resources < FurtherFactoryResources)
        {
            return;
        }

        CampBuildingSet camp = roles.Camp;
        int vehicleFactories = situation.CountOwn(camp.VehicleFactoryDefinitionId);
        int barracks = situation.CountOwn(camp.InfantryFactoryDefinitionId);
        int factory = vehicleFactories < barracks ? camp.VehicleFactoryDefinitionId : camp.InfantryFactoryDefinitionId;
        int count = Math.Min(vehicleFactories, barracks);
        if (count < (BuildingCountLimitPolicy.GetMaximumCount(factory) ?? int.MaxValue))
        {
            orders.AddBuilding(20, factory);
        }
    }

    /// <summary>Gets whether a product is unlocked, whether or not it can start now.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="definitionId">The product.</param>
    /// <returns>Whether a producer of the required level stands.</returns>
    private static bool IsUnlocked(AiWorldView world, int definitionId) => world.Evaluate(definitionId).IsVisible;
}
