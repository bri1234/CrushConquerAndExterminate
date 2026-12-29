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

/// <summary>Evaluates one opening plan and selects the first needed production request.</summary>
internal sealed class BuildGoalRunner(BuildGoalPlan plan)
{
    /// <summary>Gets whether every goal currently meets its final condition.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether the plan has finished.</returns>
    internal bool IsComplete(AiWorldView world) => plan.Goals.Count > 0 &&
        plan.Goals.All(goal => goal.Completed.IsMet(world));

    /// <summary>Activates eligible goals and returns the highest-priority missing action.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>The request, or null while waiting for observed progress.</returns>
    internal ProductionRequest? Decide(AiWorldView world)
    {
        ProductionRequest? next = null;
        foreach (BuildGoal goal in plan.Goals)
        {
            if (!goal.CanProceed(world))
            {
                continue;
            }

            goal.Activate(world);
            next ??= goal.Request(world);
        }

        return next;
    }

    /// <summary>Gives up the unit goals of a resumed match that were reached before the save.</summary>
    /// <remarks>
    /// A unit goal counts the units its own order produced, which a new instance cannot tell from the others. Its work
    /// was done when its count of units stands, or when a later goal that waits for it shows in the world: the
    /// research building comes after the camp's first vehicles, so the vehicles were ordered when it stands, however
    /// many of them are left. A unit goal ordered again would hold back the camp defense's own requests until its new
    /// units appear; on MLTI_14 the camp asked for no defender for four minutes after a resume at 10 min. The units
    /// of a resumed match belong to the managers that claimed them when they prepared. Building and upgrade goals read
    /// the world anyway and are kept.
    /// </remarks>
    /// <param name="world">The world view of the resumed match.</param>
    /// <returns>The definitions of the goals given up.</returns>
    internal int[] GiveUpHeldUnitGoals(AiWorldView world)
    {
        var reached = new HashSet<BuildGoal>();
        foreach (BuildGoal goal in plan.Goals.Reverse())
        {
            if (reached.Contains(goal) || goal.IsHeld(world))
            {
                reached.Add(goal);
                reached.UnionWith(goal.Prerequisites);
            }
        }

        var given = new List<int>();
        foreach (BuildGoal goal in plan.Goals)
        {
            if (goal is OrderedUnitGoal or NewUnitGoal && !goal.IsGivenUp && reached.Contains(goal))
            {
                goal.GiveUp();
                given.Add(goal.DefinitionId);
            }
        }

        return [.. given];
    }

    /// <summary>Gives up every unfinished building goal of a definition.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether a goal was given up.</returns>
    internal bool GiveUpBuilding(int definitionId, AiWorldView world)
    {
        bool hasGivenUp = false;
        foreach (BuildGoal goal in plan.Goals)
        {
            if (goal is BuildingGoal && goal.DefinitionId == definitionId && !goal.IsGivenUp &&
                !goal.Completed.IsMet(world))
            {
                goal.GiveUp();
                hasGivenUp = true;
            }
        }

        return hasGivenUp;
    }

    /// <summary>Forwards a command result to the goal that issued the request.</summary>
    /// <param name="requestId">The attempted request.</param>
    /// <param name="result">The immediate game command result.</param>
    internal void ReportCommandResult(Guid requestId, AiCommandResult result)
    {
        foreach (BuildGoal goal in plan.Goals)
        {
            goal.ReportCommandResult(requestId, result);
        }
    }
}
