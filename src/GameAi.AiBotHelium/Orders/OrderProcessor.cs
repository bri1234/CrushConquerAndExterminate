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
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Starts pending orders in priority order.</summary>
internal sealed class OrderProcessor
{
    /// <summary>The priority above which an order is looked at without income and resources.</summary>
    public const int UrgentPriority = 89;

    /// <summary>The priority above which a building does not wait for a quiet camp.</summary>
    public const int ImmediateBuildingPriority = 80;

    /// <summary>The resources above which an order is looked at without income.</summary>
    public const int ReserveResources = 3000;

    private readonly BuildSiteFinder _sites;

    /// <summary>Creates a processor for one match.</summary>
    /// <param name="sites">The building placement of the match.</param>
    public OrderProcessor(BuildSiteFinder sites)
    {
        ArgumentNullException.ThrowIfNull(sites);
        _sites = sites;
    }

    /// <summary>Starts what the game permits of the orders, highest priority first.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="incomeValue">The income value of the decision.</param>
    /// <param name="home">The threat at home of the decision.</param>
    public void Process(OrderList orders, AiWorldView world, AiCommandIssuer commands, int incomeValue, HomeDefense home)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(home);

        bool isConstructing = IsConstructing(world);
        var busyProducers = world.OwnOrders
            .Where(order => order.Kind == ProductionOrderKind.Product && order.RemainingCount > 0)
            .Select(order => order.ProducerEntityId)
            .ToHashSet();
        bool isUpgrading = world.OwnOrders.Any(order =>
            order.Kind == ProductionOrderKind.BuildingUpgrade && !order.IsPaused);

        foreach (HeliumOrder order in orders.Orders)
        {
            if (commands.RemainingBudget == 0)
            {
                return;
            }

            if (incomeValue <= 0 && order.Priority <= UrgentPriority && world.Resources <= ReserveResources)
            {
                continue;
            }

            switch (order.Kind)
            {
                case HeliumOrderKind.Building:
                    if (!isConstructing && world.Resources != 0 &&
                        (home.AllowsLowPriorityBuildings || order.Priority > ImmediateBuildingPriority) &&
                        TryBuild(order, world, commands, home))
                    {
                        isConstructing = true;
                    }

                    break;
                case HeliumOrderKind.Unit:
                    TryProduce(order, world, commands, busyProducers);
                    break;
                case HeliumOrderKind.Upgrade:
                    if (!isUpgrading && TryUpgrade(order, world, commands))
                    {
                        isUpgrading = true;
                    }

                    break;
            }
        }
    }

    /// <summary>Checks whether Helium already has a construction in progress.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <returns>Whether an own building is under construction or its order still runs.</returns>
    private static bool IsConstructing(AiWorldView world) =>
        world.OwnStructureObservations.Any(structure => structure.State == StructureState.Constructing) ||
        world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.Product && order.RemainingCount > 0 &&
            ProductionDefinitionCatalog.TryGet(order.DefinitionId, out ProductionDefinition? product) &&
            product.RequiresPlacement);

    /// <summary>Starts the construction of a building at its site.</summary>
    /// <param name="order">The building order.</param>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="home">The defense points of the decision.</param>
    /// <returns>Whether the construction started.</returns>
    private bool TryBuild(HeliumOrder order, AiWorldView world, AiCommandIssuer commands, HomeDefense home)
    {
        if (order.DefinitionId is >= 72 and <= 74 &&
            !world.OwnStructureObservations.Any(structure => structure.DefinitionId == order.DefinitionId))
        {
            return _sites.Find(world, home, order) is FixedVector2 reconstructionPosition &&
                commands.RebuildHeadquarters(order.DefinitionId, reconstructionPosition).Status == AiCommandStatus.Accepted;
        }

        AiStructureObservation? producer = world.FindProducers(order.DefinitionId)
            .FirstOrDefault(candidate => world.CanStart(order.DefinitionId, candidate.Id));
        if (producer is null || _sites.Find(world, home, order) is not FixedVector2 position)
        {
            return false;
        }

        return commands.Build(producer.Id, order.DefinitionId, position).Status == AiCommandStatus.Accepted;
    }

    /// <summary>Starts one unit at the first producer without a running order.</summary>
    /// <param name="order">The unit order.</param>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="busyProducers">The producers with a running order, updated when the unit starts.</param>
    /// <returns>Whether the unit started.</returns>
    private static bool TryProduce(HeliumOrder order, AiWorldView world, AiCommandIssuer commands, HashSet<Guid> busyProducers)
    {
        if (order.PrototypeConfiguration is not null)
        {
            return PrototypeOrderProcessor.TryStart(order, world, commands, busyProducers);
        }

        AiStructureObservation? producer = world.FindProducers(order.DefinitionId)
            .FirstOrDefault(candidate => !busyProducers.Contains(candidate.Id) &&
                world.CanStart(order.DefinitionId, candidate.Id));
        if (producer is null ||
            commands.Produce(producer.Id, order.DefinitionId).Status != AiCommandStatus.Accepted)
        {
            return false;
        }

        busyProducers.Add(producer.Id);
        return true;
    }

    /// <summary>Starts an upgrade through the first research building the game lets start it.</summary>
    /// <param name="order">The upgrade order.</param>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <returns>Whether the upgrade started.</returns>
    private static bool TryUpgrade(HeliumOrder order, AiWorldView world, AiCommandIssuer commands)
    {
        if (order.ReferenceId is not Guid target)
        {
            return false;
        }

        AiStructureObservation? research = world.OwnStructureObservations
            .Where(structure => UpgradeEffectResolver.IsResearchBuilding(structure.DefinitionId))
            .OrderBy(structure => structure.Id)
            .FirstOrDefault(structure => world.EvaluateUpgrade(structure.Id, target).CanStart);
        return research is not null &&
            commands.StartUpgrade(research.Id, target).Status == AiCommandStatus.Accepted;
    }
}
