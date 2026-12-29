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

using System.Diagnostics.CodeAnalysis;

namespace GameCoreLib.Actions;

/// <summary>
/// Provides the idle behaviour of every infantry definition.
/// </summary>
internal static class UnitIdleBehaviorCatalog
{
    private static readonly IReadOnlyDictionary<int, UnitIdleBehavior> BehaviorsByDefinition = Load();

    /// <summary>
    /// Tries to get the idle behaviour of one unit definition.
    /// </summary>
    /// <param name="definitionId">The unit-definition identifier.</param>
    /// <param name="behavior">Receives the matching behaviour.</param>
    /// <returns>Whether the definition acts while it is idle.</returns>
    internal static bool TryGet(
        int definitionId,
        [NotNullWhen(true)] out UnitIdleBehavior? behavior) =>
        BehaviorsByDefinition.TryGetValue(definitionId, out behavior);

    /// <summary>
    /// Loads and validates the compiled idle-behaviour rows.
    /// </summary>
    /// <returns>The behaviours keyed by unit-definition identifier.</returns>
    private static IReadOnlyDictionary<int, UnitIdleBehavior> Load()
    {
        var behaviorsByDefinition = new Dictionary<int, UnitIdleBehavior>();
        foreach ((
            int definitionId,
            int poseSelector,
            int poseFrameCount,
            uint poseTimingValue,
            bool poseLoops,
            bool hasAttackPose,
            bool spreadsPose) in UnitIdlePoseData.Create())
        {
            bool hasPose = poseSelector >= 0;
            if (hasPose != (poseFrameCount > 0) || hasPose != (poseTimingValue > 0))
            {
                throw new InvalidDataException(
                    $"Idle row {definitionId} mixes a present and an absent pose sequence.");
            }

            UnitIdlePoseAnimation? pose = hasPose
                ? new UnitIdlePoseAnimation(poseSelector, poseFrameCount, poseTimingValue, poseLoops)
                : null;
            if (!behaviorsByDefinition.TryAdd(
                    definitionId,
                    new UnitIdleBehavior(definitionId, pose, hasAttackPose, spreadsPose)))
            {
                throw new InvalidDataException($"Idle row {definitionId} is declared twice.");
            }
        }

        return behaviorsByDefinition;
    }
}
