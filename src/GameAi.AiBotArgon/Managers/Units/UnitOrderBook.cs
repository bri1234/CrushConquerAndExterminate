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

using GameCoreLib.Ai;

namespace GameAi.AiBotArgon.Managers.Units;

/// <summary>Tracks a manager's unit orders and the living units assigned to them.</summary>
internal sealed class UnitOrderBook
{
    private readonly List<UnitOrder> _orders = [];
    private readonly HashSet<Guid> _assignedUnitIds = [];

    /// <summary>Gets the living units assigned to this manager.</summary>
    internal IReadOnlySet<Guid> AssignedUnitIds => _assignedUnitIds;

    /// <summary>Gets whether an opening order still needs to claim produced units.</summary>
    internal bool HasIncompleteOrders => _orders.Any(order => !order.IsCompleted);

    /// <summary>Assigns units already present when this manager is prepared.</summary>
    /// <param name="unitIds">The identifiers of the units to assign.</param>
    internal void AssignExistingUnits(IEnumerable<Guid> unitIds)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        _assignedUnitIds.UnionWith(unitIds);
    }

    /// <summary>Registers an order for new units.</summary>
    /// <param name="definitionId">The requested unit definition.</param>
    /// <param name="count">The number of new units.</param>
    /// <returns>The registered order.</returns>
    internal UnitOrder OrderUnits(int definitionId, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        var order = new UnitOrder(definitionId, count);
        _orders.Add(order);
        return order;
    }

    /// <summary>Hands units over to another manager, which claims them in the same decision.</summary>
    /// <param name="unitIds">The units this manager no longer owns.</param>
    internal void Release(IEnumerable<Guid> unitIds)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        _assignedUnitIds.ExceptWith(unitIds);
    }

    /// <summary>Forgets an order whose units will not come, so it claims no later unit.</summary>
    /// <param name="order">The order to forget.</param>
    internal void Cancel(UnitOrder order) => _orders.Remove(order);

    /// <summary>Claims newly produced units and removes units that no longer exist.</summary>
    /// <param name="world">The current world observation.</param>
    /// <param name="isOwnedElsewhere">Tells whether another manager already owns a unit.</param>
    internal void Update(AiWorldView world, Func<Guid, bool> isOwnedElsewhere)
    {
        foreach (UnitOrder order in _orders)
        {
            order.ClaimUnits(world, _assignedUnitIds, isOwnedElsewhere);
        }

        _assignedUnitIds.IntersectWith(world.OwnUnitObservations.Select(unit => unit.Id));
    }
}
