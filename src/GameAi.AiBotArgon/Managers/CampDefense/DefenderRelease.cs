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

using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Chooses the strongest defenders the army can take without exposing the camp.</summary>
internal static class DefenderRelease
{
    /// <summary>The fit defenders the camp keeps beyond what its areas demand when it hands units to combat.</summary>
    internal const int ReleaseMargin = 2;

    /// <summary>Reserves the defense demand and margin while the camp still stands.</summary>
    internal static int Count(bool lost, int available, int demand, int room) =>
        lost ? available : Math.Max(0, Math.Min(available - demand - ReleaseMargin, room));

    /// <summary>Ranks eligible defenders by ground power and breaks ties by identifier.</summary>
    internal static Guid[] Select(AiMobileObservation[] candidates, bool lost, int demand, int room) =>
        [.. candidates.OrderByDescending(unit => CombatPower.Of(unit, againstAir: false))
            .ThenBy(unit => unit.Id)
            .Take(Count(lost, candidates.Length, demand, room))
            .Select(unit => unit.Id)];
}
