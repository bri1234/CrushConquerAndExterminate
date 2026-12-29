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

using GameCoreLib.Production;
using GameRecordingLib.Records;

namespace GameRecordingLib;

/// <summary>
/// Compares the production orders after every tick with the previous tick and reports changes.
/// </summary>
internal sealed class ProductionOrderTracker
{
    private readonly Dictionary<Guid, TrackedOrder> _orders = [];
    private readonly HashSet<Guid> _seen = [];

    /// <summary>The facts of one order at the end of the previous tick.</summary>
    /// <param name="Order">The live order.</param>
    /// <param name="Completed">The products finished so far.</param>
    /// <param name="Paused">Whether the order was paused.</param>
    private sealed record TrackedOrder(ProductionOrder Order, int Completed, bool Paused);

    /// <summary>Registers the orders of the first tick without reporting them.</summary>
    /// <param name="production">The production system of the prepared match.</param>
    internal void Initialize(ProductionSystem production)
    {
        _orders.Clear();
        foreach (ProductionOrder order in production.Orders)
        {
            _orders.Add(order.Id, Track(order));
        }
    }

    /// <summary>Compares the orders with the previous tick and writes every change.</summary>
    /// <param name="production">The production system after the applied tick.</param>
    /// <param name="tick">The applied tick.</param>
    /// <param name="events">The receiver of the change events.</param>
    internal void Update(ProductionSystem production, int tick, Action<RecordedEvent> events)
    {
        _seen.Clear();
        foreach (ProductionOrder order in production.Orders)
        {
            _seen.Add(order.Id);
            if (!_orders.TryGetValue(order.Id, out TrackedOrder? tracked))
            {
                events(new OrderCreatedEvent(tick, order.Id, order.PlayerId, order.ProducerEntityId, order.Kind,
                    order.DefinitionId, EntityFacts.Name(order.DefinitionId),
                    order.RemainingCount + order.CompletedCount, order.TotalCost, order.TargetEntityId));
                tracked = Track(order) with { Completed = 0 };
            }

            if (order.CompletedCount > tracked.Completed)
            {
                events(new ProductCompletedEvent(tick, order.Id, order.PlayerId, order.ProducerEntityId,
                    order.DefinitionId, EntityFacts.Name(order.DefinitionId), order.CompletedCount - tracked.Completed));
            }

            if (order.IsPaused != tracked.Paused)
            {
                events(new OrderPauseChangedEvent(tick, order.Id, order.PlayerId, order.IsPaused));
            }

            _orders[order.Id] = Track(order);
        }

        // Orders change in place, so a removed order still tells what happened in its last tick.
        foreach (TrackedOrder gone in _orders.Values.Where(tracked => !_seen.Contains(tracked.Order.Id)).ToArray())
        {
            ProductionOrder order = gone.Order;
            if (order.CompletedCount > gone.Completed)
            {
                events(new ProductCompletedEvent(tick, order.Id, order.PlayerId, order.ProducerEntityId,
                    order.DefinitionId, EntityFacts.Name(order.DefinitionId), order.CompletedCount - gone.Completed));
            }

            events(new OrderRemovedEvent(tick, order.Id, order.PlayerId, order.DefinitionId,
                EntityFacts.Name(order.DefinitionId), order.RemainingCount == 0 ? "completed" : "cancelled",
                order.CompletedCount, order.RemainingCount, order.PaidCost));
            _orders.Remove(order.Id);
        }
    }

    /// <summary>Captures the current facts of an order.</summary>
    /// <param name="order">The live order.</param>
    /// <returns>The tracked facts.</returns>
    private static TrackedOrder Track(ProductionOrder order) =>
        new(order, order.CompletedCount, order.IsPaused);
}
