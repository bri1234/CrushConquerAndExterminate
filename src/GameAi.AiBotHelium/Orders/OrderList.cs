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

using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Maintains the priority order of pending requests for one decision.</summary>
internal sealed class OrderList
{
    /// <summary>The number of orders the list takes at most.</summary>
    public const int Capacity = 32;

    private readonly List<HeliumOrder> _orders = [];

    /// <summary>Gets the orders, highest priority first.</summary>
    public IReadOnlyList<HeliumOrder> Orders => _orders;

    /// <summary>Asks for a building.</summary>
    /// <param name="priority">The priority of the rule.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="anchorId">The extractor a power station belongs to, or null.</param>
    public void AddBuilding(int priority, int definitionId, Guid? anchorId = null) =>
        Add(new HeliumOrder(priority, HeliumOrderKind.Building, definitionId, anchorId));

    /// <summary>Asks for a unit.</summary>
    /// <param name="priority">The priority of the rule.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="configuration">The configuration of a modular unit, or null for a regular unit.</param>
    public void AddUnit(int priority, int definitionId, PrototypeConfiguration? configuration = null) =>
        Add(new HeliumOrder(priority, HeliumOrderKind.Unit, definitionId, PrototypeConfiguration: configuration));

    /// <summary>Asks for the upgrade of one building.</summary>
    /// <param name="priority">The priority of the rule.</param>
    /// <param name="definitionId">The definition of the building.</param>
    /// <param name="buildingId">The building to upgrade.</param>
    public void AddUpgrade(int priority, int definitionId, Guid buildingId) =>
        Add(new HeliumOrder(priority, HeliumOrderKind.Upgrade, definitionId, buildingId));

    /// <summary>Inserts an order behind every order of the same or a higher priority.</summary>
    /// <param name="order">The new order.</param>
    private void Add(HeliumOrder order)
    {
        if (_orders.Count == Capacity)
        {
            return;
        }

        int index = _orders.FindIndex(existing => existing.Priority < order.Priority);
        _orders.Insert(index < 0 ? _orders.Count : index, order);
    }
}
