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

namespace GameAi.AiBotHelium.Orders;

/// <summary>Requests a transporter when some movement classes cannot reach enemy buildings.</summary>
/// <remarks>
/// The transporter must be unlocked, an enemy building must exist, the reach mask of the enemy
/// buildings must lack a bit and the income value must be at least 2. Helium then keeps fewer than
/// <c>min(6, 2 · (barracks + vehicle factories))</c> transporters and fewer than half as many as
/// its vehicles.
/// </remarks>
internal static class TransporterRule
{
    /// <summary>The priority of the transporter order.</summary>
    public const int Priority = 40;

    /// <summary>The number of transporters at most.</summary>
    public const int MaximumTransporters = 6;

    /// <summary>The number of transporters per factory at most.</summary>
    public const int TransportersPerFactory = 2;

    /// <summary>The income value a transporter needs at least.</summary>
    public const int MinimumIncomeValue = 2;

    /// <summary>Adds the transporter order of one decision.</summary>
    /// <param name="orders">The order list of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="facts">The facts of the decision.</param>
    public static void AddOrder(OrderList orders, HeliumRoles roles, ProductionFacts facts)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(facts);

        if (!facts.UnlockedDefinitionIds.Contains(roles.TransporterDefinitionId) || !facts.HasEnemyBuildings ||
            facts.EnemyReachMask == RegionGraph.AllMovementMask || facts.IncomeValue < MinimumIncomeValue)
        {
            return;
        }

        int limit = Math.Min(MaximumTransporters, TransportersPerFactory * (facts.BarracksCount + facts.VehicleFactoryCount));
        if (facts.TransporterCount < limit && facts.TransporterCount < facts.OwnVehicleCount / 2)
        {
            orders.AddUnit(Priority, roles.TransporterDefinitionId);
        }
    }
}
