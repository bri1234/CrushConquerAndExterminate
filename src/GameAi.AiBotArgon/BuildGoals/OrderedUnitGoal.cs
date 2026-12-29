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
using GameAi.AiBotArgon.Managers.Units;
using GameCoreLib.Ai;

namespace GameAi.AiBotArgon.BuildGoals;

/// <summary>Schedules a manager-owned unit order within the opening build plan.</summary>
/// <param name="index">The goal's position in the build plan.</param>
/// <param name="owner">The unit manager that owns the order.</param>
/// <param name="order">The order owned by the unit manager.</param>
/// <param name="budgetClass">The spending class of the order's request.</param>
internal sealed class OrderedUnitGoal(int index, IUnitOrderOwner owner, UnitOrder order, BudgetClass budgetClass)
    : BuildGoal(index, order.DefinitionId, budgetClass)
{
    /// <summary>Gives the goal up and withdraws its order, so that the owner claims no unit for it.</summary>
    internal override void GiveUp()
    {
        base.GiveUp();
        owner.CancelOrder(order);
    }

    /// <inheritdoc/>
    internal override bool IsHeld(AiWorldView world) =>
        world.OwnUnitObservations.Count(unit => unit.DefinitionId == DefinitionId) >= order.Count;

    /// <inheritdoc/>
    protected override void OnActivate(AiWorldView world) => order.Activate(world);

    /// <inheritdoc/>
    protected override bool IsStarted(AiWorldView world) => order.IsStarted(world);

    /// <inheritdoc/>
    protected override bool IsCompleted(AiWorldView world) => order.IsCompleted;

    /// <inheritdoc/>
    protected override bool NeedsRequest(AiWorldView world) => !order.IsStarted(world);

    /// <inheritdoc/>
    protected override ProductionRequest CreateRequest() => order.CreateRequest(Class);
}
