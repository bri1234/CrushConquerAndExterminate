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

namespace GameAi.AiBotArgon.BuildGoals;

/// <summary>The observed milestone on which another goal may depend.</summary>
internal enum BuildGoalMilestone
{
    Started,
    Operational,
    Completed,
}

/// <summary>A prerequisite tied to one goal and one of its milestones.</summary>
internal sealed class BuildGoalCondition(BuildGoal goal, BuildGoalMilestone milestone)
{
    /// <summary>Gets the goal that owns this condition.</summary>
    internal BuildGoal Goal => goal;

    /// <summary>Checks the prerequisite against the current world.</summary>
    /// <param name="world">The current world observation.</param>
    /// <returns>Whether the milestone and all of its own prerequisites hold.</returns>
    internal bool IsMet(AiWorldView world) => goal.Meets(milestone, world);
}
