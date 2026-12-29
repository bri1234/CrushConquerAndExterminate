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
using GameCoreLib.Ai;
using GameCoreLib.Production;

namespace GameAi.AiBotArgon.Managers.Units;

/// <summary>Tracks one requested group of newly built units for a manager.</summary>
/// <param name="definitionId">The unit definition to produce.</param>
/// <param name="count">The number of new units requested.</param>
internal sealed class UnitOrder(int definitionId, int count)
{
    private HashSet<Guid> _initialUnitIds = [];

    /// <summary>The units every production order of the definition held at activation, ordered and completed.</summary>
    private Dictionary<Guid, int> _initialOrderSizes = [];
    private readonly HashSet<Guid> _claimedUnitIds = [];
    private bool _active;
    private bool _started;

    /// <summary>Gets the requested unit definition.</summary>
    internal int DefinitionId { get; } = definitionId;

    /// <summary>Gets the number of new units requested.</summary>
    internal int Count { get; } = count;

    /// <summary>Gets whether the requested number of new units has been claimed.</summary>
    internal bool IsCompleted => _claimedUnitIds.Count >= Count;

    /// <summary>Captures units and production orders that predate this request.</summary>
    /// <param name="world">The world when the build plan releases the request.</param>
    internal void Activate(AiWorldView world)
    {
        _initialUnitIds = world.OwnUnitObservations.Where(unit => unit.DefinitionId == DefinitionId)
            .Select(unit => unit.Id).ToHashSet();
        _initialOrderSizes = world.OwnOrders.Where(order => order.DefinitionId == DefinitionId)
            .ToDictionary(order => order.Id, order => order.RemainingCount + order.CompletedCount);
        _active = true;
    }

    /// <summary>Checks whether a production order grew by the requested units or all of them have appeared.</summary>
    /// <remarks>
    /// The game adds equal products to an order already running, so the request shows as a new order or as an order
    /// that grew by the requested count since activation. In a resumed match the camp defense's order of the same
    /// vehicle was running when the opening asked for its three; counting only new orders, the opening asked again in
    /// every decision, 35 times in a minute.
    /// </remarks>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether the production step has started.</returns>
    internal bool IsStarted(AiWorldView world)
    {
        _started |= IsCompleted || world.OwnOrders.Any(order =>
            order.Kind == ProductionOrderKind.Product && order.DefinitionId == DefinitionId &&
            order.RemainingCount + order.CompletedCount - _initialOrderSizes.GetValueOrDefault(order.Id) >= Count);
        return _started;
    }

    /// <summary>Creates the production request for the units owned by the manager.</summary>
    /// <param name="budgetClass">The spending class of the request.</param>
    /// <returns>A request for the full group.</returns>
    internal ProductionRequest CreateRequest(BudgetClass budgetClass = BudgetClass.Economy) =>
        new(Guid.NewGuid(), ProductionRequestKind.Produce, DefinitionId, Count, budgetClass);

    /// <summary>Claims newly observed units while leaving earlier and already claimed units alone.</summary>
    /// <param name="world">The current world observation.</param>
    /// <param name="assignedUnitIds">Unit identifiers already assigned to the manager.</param>
    /// <param name="isOwnedElsewhere">Tells whether another manager already owns a unit.</param>
    internal void ClaimUnits(AiWorldView world, HashSet<Guid> assignedUnitIds, Func<Guid, bool> isOwnedElsewhere)
    {
        if (!_active || !_started || IsCompleted)
        {
            return;
        }

        foreach (AiMobileObservation unit in world.OwnUnitObservations)
        {
            if (unit.DefinitionId != DefinitionId || _initialUnitIds.Contains(unit.Id) ||
                isOwnedElsewhere(unit.Id) || !assignedUnitIds.Add(unit.Id))
            {
                continue;
            }

            _claimedUnitIds.Add(unit.Id);
            if (IsCompleted)
            {
                break;
            }
        }
    }
}
