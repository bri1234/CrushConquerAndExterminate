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

using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameApp.Sidebar;

/// <summary>
/// Aggregates one player's active unit orders into the counters shown on sidebar product icons.
/// </summary>
internal static class GameSidebarProductionQueueView
{
    /// <summary>
    /// Creates the queue counter and progress of every product one player currently produces.
    /// </summary>
    /// <param name="orders">All active and paused production orders.</param>
    /// <param name="playerId">The player whose sidebar is displayed.</param>
    /// <returns>The queue state keyed by producing building and product.</returns>
    internal static IReadOnlyDictionary<GameSidebarProductionQueueKey, GameSidebarProductionQueueEntry> Create(
        IReadOnlyList<ProductionOrder> orders,
        int playerId)
    {
        ArgumentNullException.ThrowIfNull(orders);
        var entries = new Dictionary<GameSidebarProductionQueueKey, GameSidebarProductionQueueEntry>();
        foreach (ProductionOrder order in orders
            .Where(order =>
                order.Kind == ProductionOrderKind.Product &&
                order.PlayerId == playerId &&
                order.TargetEntityId is null)
            .OrderBy(order => order.Id))
        {
            var key = new GameSidebarProductionQueueKey(
                order.ProducerEntityId,
                order.DefinitionId,
                order.PrototypeConfigurationWord);
            entries.TryGetValue(key, out GameSidebarProductionQueueEntry existing);
            entries[key] = new GameSidebarProductionQueueEntry(
                checked(existing.Count + order.RemainingCount),
                existing.Count == 0 ? order.Progress : existing.Progress);
        }

        return entries;
    }

    /// <summary>
    /// Gets the queue state of one product in one building, or an empty counter.
    /// </summary>
    /// <param name="entries">The queue state keyed by producer and product.</param>
    /// <param name="producerId">The producing building.</param>
    /// <param name="definitionId">The product definition identifier.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a queued prototype, or zero for a regular product.
    /// </param>
    /// <returns>The queue counter and progress of the product in that building.</returns>
    internal static GameSidebarProductionQueueEntry Get(
        IReadOnlyDictionary<GameSidebarProductionQueueKey, GameSidebarProductionQueueEntry> entries,
        Guid producerId,
        int definitionId,
        int prototypeConfigurationWord = 0)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries.TryGetValue(
            new GameSidebarProductionQueueKey(producerId, definitionId, prototypeConfigurationWord),
            out GameSidebarProductionQueueEntry entry)
            ? entry
            : new GameSidebarProductionQueueEntry(0, Fixed64.Zero);
    }
}
