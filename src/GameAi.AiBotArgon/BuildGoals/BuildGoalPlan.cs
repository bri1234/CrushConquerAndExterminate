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

namespace GameAi.AiBotArgon.BuildGoals;

/// <summary>Defines construction goals and their ordered prerequisites for one opening or camp standard.</summary>
/// <param name="budgetClass">The spending class of every request of the plan.</param>
internal sealed class BuildGoalPlan(BudgetClass budgetClass = BudgetClass.Economy)
{
    private readonly List<BuildGoal> _goals = [];

    /// <summary>Gets the goals in their priority order.</summary>
    internal IReadOnlyList<BuildGoal> Goals => _goals;

    /// <summary>Adds a goal to build a given number of operational structures.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="count">The required structure count.</param>
    /// <returns>The goal whose milestones can be used as prerequisites.</returns>
    internal BuildGoal Build(int definitionId, int count = 1) =>
        Add(new BuildingGoal(_goals.Count, definitionId, count, budgetClass));

    /// <summary>Adds a goal to observe an order or existing units.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="count">The required unit count.</param>
    /// <returns>The goal whose milestones can be used as prerequisites.</returns>
    internal BuildGoal EnsureUnits(int definitionId, int count) =>
        Add(new UnitGoal(_goals.Count, definitionId, count, budgetClass));

    /// <summary>Adds an order for new units assigned to a manager.</summary>
    /// <param name="owner">The manager that owns the order and its units.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="count">The number of new units to order.</param>
    /// <returns>The goal whose milestones can be used as prerequisites.</returns>
    internal BuildGoal OrderUnits(IUnitOrderOwner owner, int definitionId, int count)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return Add(new OrderedUnitGoal(_goals.Count, owner, owner.OrderUnits(definitionId, count), budgetClass));
    }

    /// <summary>Adds a goal to produce units beyond those already present at activation.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="count">The required new-unit count.</param>
    /// <returns>The goal whose milestones can be used as prerequisites.</returns>
    internal BuildGoal ProduceNewUnits(int definitionId, int count) =>
        Add(new NewUnitGoal(_goals.Count, definitionId, count, budgetClass));

    /// <summary>Adds a goal to upgrade a building to a given level.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="level">The required upgrade level.</param>
    /// <returns>The goal whose milestones can be used as prerequisites.</returns>
    internal BuildGoal Upgrade(int definitionId, int level) =>
        Add(new UpgradeGoal(_goals.Count, definitionId, level, budgetClass));

    /// <summary>Records a goal and returns it for a fluent dependency declaration.</summary>
    /// <param name="goal">The goal to add.</param>
    /// <returns>The added goal.</returns>
    private BuildGoal Add(BuildGoal goal)
    {
        _goals.Add(goal);
        return goal;
    }
}
