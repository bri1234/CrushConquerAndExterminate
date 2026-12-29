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

namespace GameAi.AiBotArgon.BuildGoals;

/// <summary>One per-match construction goal and its prerequisites and pending request.</summary>
internal abstract class BuildGoal
{
    private readonly List<BuildGoalCondition> _requirements = [];
    private ProductionRequest? _request;
    private int? _acceptedTick;
    private int _observedTick;
    private bool _active;

    /// <summary>Creates a goal at its fixed place in a plan.</summary>
    /// <param name="index">The goal's position in the plan.</param>
    /// <param name="definitionId">The product or building definition.</param>
    /// <param name="budgetClass">The spending class of the goal's requests.</param>
    protected BuildGoal(int index, int definitionId, BudgetClass budgetClass)
    {
        Index = index;
        DefinitionId = definitionId;
        Class = budgetClass;
        Started = new(this, BuildGoalMilestone.Started);
        Operational = new(this, BuildGoalMilestone.Operational);
        Completed = new(this, BuildGoalMilestone.Completed);
    }

    /// <summary>Gets the position that gives this goal priority over later goals.</summary>
    internal int Index { get; }

    /// <summary>Gets the definition affected by this goal.</summary>
    internal int DefinitionId { get; }

    /// <summary>Gets whether the plan gave this goal up, so that it counts as reached and requests nothing.</summary>
    internal bool IsGivenUp { get; private set; }

    /// <summary>Gets the spending class of the goal's requests.</summary>
    protected BudgetClass Class { get; }

    /// <summary>Gets the condition that the work has begun.</summary>
    internal BuildGoalCondition Started { get; }

    /// <summary>Gets the condition that the building is operational.</summary>
    internal BuildGoalCondition Operational { get; }

    /// <summary>Gets the condition that this goal has reached its final state.</summary>
    internal BuildGoalCondition Completed { get; }

    /// <summary>Adds milestones of earlier goals that must hold before this goal can proceed.</summary>
    /// <param name="requirements">The required milestones.</param>
    /// <returns>This goal for fluent plan construction.</returns>
    internal BuildGoal After(params BuildGoalCondition[] requirements)
    {
        foreach (BuildGoalCondition requirement in requirements)
        {
            if (requirement.Goal.Index >= Index)
            {
                throw new ArgumentException("A goal may depend only on earlier goals.", nameof(requirements));
            }

            _requirements.Add(requirement);
        }

        return this;
    }

    /// <summary>Checks whether all prerequisites currently hold.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether this goal may proceed.</returns>
    internal bool CanProceed(AiWorldView world) => _requirements.All(requirement => requirement.IsMet(world));

    /// <summary>Activates a goal the first time its prerequisites hold.</summary>
    /// <param name="world">The world at activation.</param>
    internal void Activate(AiWorldView world)
    {
        if (_active)
        {
            return;
        }

        _active = true;
        OnActivate(world);
    }

    /// <summary>Gives the goal up: it counts as reached from now on and requests nothing more.</summary>
    internal virtual void GiveUp() => IsGivenUp = true;

    /// <summary>Gets the goals this goal waits for.</summary>
    internal IEnumerable<BuildGoal> Prerequisites => _requirements.Select(requirement => requirement.Goal);

    /// <summary>Checks whether the world of a resumed match shows that this goal's work was done or begun.</summary>
    /// <remarks>
    /// A building or upgrade shows by itself or by its order. Units show only while their count stands, because a goal
    /// counts the units its own order produced.
    /// </remarks>
    /// <param name="world">The world view of the resumed match.</param>
    /// <returns>Whether the work shows in the world.</returns>
    internal virtual bool IsHeld(AiWorldView world) => IsStarted(world);

    /// <summary>Checks a milestone, including all prerequisites of the goal.</summary>
    /// <param name="milestone">The milestone to check.</param>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether the milestone currently holds; always for a goal given up.</returns>
    internal bool Meets(BuildGoalMilestone milestone, AiWorldView world)
    {
        if (IsGivenUp)
        {
            return true;
        }

        if (!_active || !CanProceed(world))
        {
            return false;
        }

        return milestone switch
        {
            BuildGoalMilestone.Started => IsStarted(world),
            BuildGoalMilestone.Operational => IsOperational(world),
            _ => IsCompleted(world),
        };
    }

    /// <summary>Gets a stable request while work is needed, or creates a new one after an accepted attempt vanished.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>The request to send, or null when no command is needed.</returns>
    internal ProductionRequest? Request(AiWorldView world)
    {
        _observedTick = world.CurrentTick;
        if (IsGivenUp || !NeedsRequest(world))
        {
            _request = null;
            _acceptedTick = null;
            return null;
        }

        if (_acceptedTick is int tick && tick >= world.CurrentTick)
        {
            return null;
        }

        if (_request is null || _acceptedTick is not null)
        {
            _request = CreateRequest();
            _acceptedTick = null;
        }

        return _request;
    }

    /// <summary>Records the accepted command without treating it as observed production.</summary>
    /// <param name="requestId">The request whose command was attempted.</param>
    /// <param name="result">The command submission result.</param>
    internal void ReportCommandResult(Guid requestId, AiCommandResult result)
    {
        if (_request?.Id == requestId && result.Accepted)
        {
            _acceptedTick = _observedTick;
        }
    }

    /// <summary>Captures any goal-specific baseline at first activation.</summary>
    /// <param name="world">The world at activation.</param>
    protected virtual void OnActivate(AiWorldView world)
    {
    }

    /// <summary>Checks whether the goal has begun.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether work has begun.</returns>
    protected abstract bool IsStarted(AiWorldView world);

    /// <summary>Checks whether the goal's building is operational.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether it is operational.</returns>
    protected virtual bool IsOperational(AiWorldView world) => IsCompleted(world);

    /// <summary>Checks whether the goal has reached its final state.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether it is complete.</returns>
    protected abstract bool IsCompleted(AiWorldView world);

    /// <summary>Checks whether another production command is needed.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether to request work.</returns>
    protected abstract bool NeedsRequest(AiWorldView world);

    /// <summary>Creates a new uniquely identified production request.</summary>
    /// <returns>The request.</returns>
    protected abstract ProductionRequest CreateRequest();
}
