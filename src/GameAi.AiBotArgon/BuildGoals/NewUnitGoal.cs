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

namespace GameAi.AiBotArgon.BuildGoals;

/// <summary>Produces units not present when this goal first became eligible.</summary>
internal sealed class NewUnitGoal(int index, int definitionId, int count, BudgetClass budgetClass)
    : BuildGoal(index, definitionId, budgetClass)
{
    private HashSet<Guid> _initialUnitIds = [];
    private bool _completed;

    /// <inheritdoc/>
    internal override bool IsHeld(AiWorldView world) =>
        world.OwnUnitObservations.Count(unit => unit.DefinitionId == DefinitionId) >= count;

    /// <inheritdoc/>
    protected override void OnActivate(AiWorldView world) => _initialUnitIds = world.OwnUnitObservations
        .Where(unit => unit.DefinitionId == DefinitionId)
        .Select(unit => unit.Id)
        .ToHashSet();

    /// <inheritdoc/>
    protected override bool IsStarted(AiWorldView world) => IsCompleted(world) || world.OwnOrders.Any(order =>
        order.Kind == ProductionOrderKind.Product && order.DefinitionId == DefinitionId &&
        order.RemainingCount + order.CompletedCount >= count);

    /// <inheritdoc/>
    protected override bool IsCompleted(AiWorldView world)
    {
        _completed |= world.OwnUnitObservations.Count(unit => unit.DefinitionId == DefinitionId &&
            !_initialUnitIds.Contains(unit.Id)) >= count;
        return _completed;
    }

    /// <inheritdoc/>
    protected override bool NeedsRequest(AiWorldView world) => !IsStarted(world);

    /// <inheritdoc/>
    protected override ProductionRequest CreateRequest() =>
        new(Guid.NewGuid(), ProductionRequestKind.Produce, DefinitionId, count, Class);
}
