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

namespace GameCoreLib.Production;

/// <summary>Maintains quantities in the shared, ordered production list.</summary>
internal sealed class ProductionQueue(IReadOnlyList<ProductionOrder> orders, Action<ProductionOrder> cancelAndRefund)
{
    /// <summary>
    /// Determines whether a queue counter can take the requested further copies.
    /// </summary>
    /// <param name="queuedCount">The copies the counter currently holds.</param>
    /// <param name="quantity">The requested copies, or the continuous production count.</param>
    /// <returns>Whether the request fits, which continuous production no longer does.</returns>
    public static bool CanQueue(int queuedCount, int quantity) =>
        quantity == ProductionSystem.ContinuousProductionCount
            ? queuedCount <= ProductionSystem.MaximumProductQueueCount
            : (long)queuedCount + quantity <= ProductionSystem.MaximumProductQueueCount;

    /// <summary>
    /// Finds the running order of one unit product.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product.</param>
    /// <returns>The order identifier, or <see langword="null"/> without a running order.</returns>
    public Guid? FindProductOrderId(int playerId, Guid producerEntityId, int productDefinitionId) =>
        FindUnitOrder(
            playerId,
            producerEntityId,
            productDefinitionId,
            prototypeConfigurationWord: 0)?.Id;

    /// <summary>
    /// Removes one queued copy from a unit order and cancels the order at counter zero.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a queued prototype, or zero for a regular product.
    /// </param>
    /// <returns>The remaining queue counter, which is zero when the order was cancelled.</returns>
    public int DecreaseProductQuantity(
        int playerId,
        Guid producerEntityId,
        int productDefinitionId,
        int prototypeConfigurationWord = 0)
    {
        ProductionOrder order = FindUnitOrder(
                playerId,
                producerEntityId,
                productDefinitionId,
                prototypeConfigurationWord)
            ?? throw new KeyNotFoundException(
                $"Player {playerId} has no queued product {productDefinitionId} " +
                $"in building {producerEntityId}.");
        if (!order.DecreaseRemainingCount())
        {
            return order.RemainingCount;
        }

        cancelAndRefund(order);
        return 0;
    }

    /// <summary>
    /// Gets the queue counter one producer currently holds for a unit product.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a queued prototype, or zero for a regular product.
    /// </param>
    /// <returns>The queued copy count, or zero without a matching order.</returns>
    public int GetProductQuantity(
        int playerId,
        Guid producerEntityId,
        int productDefinitionId,
        int prototypeConfigurationWord = 0) =>
        FindUnitOrder(
            playerId,
            producerEntityId,
            productDefinitionId,
            prototypeConfigurationWord)?.RemainingCount ?? 0;

    /// <summary>
    /// Finds the single repeatable unit order of one producer and product.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a queued prototype, or zero for a regular product.
    /// </param>
    /// <returns>The matching order, or <see langword="null"/> when none is queued.</returns>
    internal ProductionOrder? FindUnitOrder(
        int playerId,
        Guid producerEntityId,
        int productDefinitionId,
        int prototypeConfigurationWord) =>
        orders.FirstOrDefault(order =>
            order.Kind == ProductionOrderKind.Product &&
            order.PlayerId == playerId &&
            order.ProducerEntityId == producerEntityId &&
            order.DefinitionId == productDefinitionId &&
            order.PrototypeConfigurationWord == prototypeConfigurationWord &&
            order.TargetEntityId is null);


    /// <summary>Checks the queue limit and merges additional copies into an existing unit order.</summary>
    internal ProductionOrder? TryMerge(int playerId, Guid producerEntityId, int definitionId,
        int prototypeConfigurationWord, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ProductionOrder? queued = FindUnitOrder(playerId, producerEntityId, definitionId, prototypeConfigurationWord);
        if (!CanQueue(queued?.RemainingCount ?? 0, quantity))
        {
            throw new InvalidOperationException(
                $"Product {definitionId} cannot exceed its queue limit of {ProductionSystem.MaximumProductQueueCount} copies.");
        }

        queued?.IncreaseRemainingCount(quantity);
        return queued;
    }
}
