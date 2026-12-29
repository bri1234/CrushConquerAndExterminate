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

namespace GameAi.AiBotArgon.Perception;

/// <summary>The combat strength of a group of fighters against ground targets and against aircraft.</summary>
/// <remarks>The strengths are sums of <see cref="CombatPower"/>, so two groups combine by addition.</remarks>
/// <param name="AgainstGround">The strength against units and structures on the ground.</param>
/// <param name="AgainstAir">The strength against aircraft.</param>
public readonly record struct CombatStrength(int AgainstGround, int AgainstAir)
{
    /// <summary>Combines the strengths of two groups.</summary>
    /// <param name="first">The first group.</param>
    /// <param name="second">The second group.</param>
    /// <returns>The strength of both groups together.</returns>
    public static CombatStrength operator +(CombatStrength first, CombatStrength second) =>
        new(first.AgainstGround + second.AgainstGround, first.AgainstAir + second.AgainstAir);
}
