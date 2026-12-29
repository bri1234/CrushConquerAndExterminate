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

using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>How a sortie of the squad ended.</summary>
internal enum SortieOutcome
{
    /// <summary>Nothing the squad knew of was left at the target, and the squad came back to the staging point.</summary>
    Cleared,

    /// <summary>The squad retreated from a stronger enemy and came back to the staging point.</summary>
    Retreated,

    /// <summary>The squad lost every member, or the camp recalled them.</summary>
    Lost,

    /// <summary>No ground path leads to the target, so the squad never departed.</summary>
    Unreachable,
}

/// <summary>The end of a sortie, published by the combat manager for one decision.</summary>
/// <param name="Target">The tile the squad attacked or tried to reach.</param>
/// <param name="Outcome">How the sortie ended.</param>
/// <param name="Killed">The value the sortie destroyed as far as observed (<see cref="SortieLedger"/>).</param>
/// <param name="Lost">The value of the sortie's members lost.</param>
internal sealed record SortieEnd(Point Target, SortieOutcome Outcome, int Killed = 0, int Lost = 0);
