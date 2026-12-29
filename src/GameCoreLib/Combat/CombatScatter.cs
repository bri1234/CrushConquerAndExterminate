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

using GameCoreLib.Entity;

namespace GameCoreLib.Combat;

/// <summary>
/// Displaces the point a shot actually lands on.
/// </summary>
/// <remarks>
/// The scatter is purely about where the shot lands; it never changes the hit chance. For a
/// weapon with an area effect it matters twice over, because the displaced impact point drags
/// the whole blast radius with it.
/// </remarks>
internal static class CombatScatter
{
    /// <summary>The displacement applied to targets of the two smaller size classes.</summary>
    private const int SmallTargetSpreadInPixels = 8;

    /// <summary>The displacement applied to targets of the two larger size classes.</summary>
    private const int LargeTargetSpreadInPixels = 16;

    /// <summary>The first size class counted as large.</summary>
    private const int FirstLargeSizeClass = 2;

    /// <summary>
    /// Displaces an impact point by a random offset drawn from the shooter's stream.
    /// </summary>
    /// <param name="shooter">The firing entity, whose stream provides the offset.</param>
    /// <param name="impactPoint">The exact point the shot was aimed at.</param>
    /// <param name="weapon">The weapon being fired.</param>
    /// <param name="targetSizeClass">The size class of the target, or minus one for ground shots.</param>
    /// <returns>The displaced impact point.</returns>
    /// <remarks>
    /// Larger targets scatter twice as wide, which spreads the impacts over their bigger
    /// silhouette instead of stacking them all on the centre point.
    /// </remarks>
    internal static FixedVector2 Apply(
        GameEntity shooter,
        FixedVector2 impactPoint,
        WeaponDefinition weapon,
        int targetSizeClass)
    {
        ArgumentNullException.ThrowIfNull(shooter);
        ArgumentNullException.ThrowIfNull(weapon);
        if (weapon.Flags.HasFlag(WeaponFlags.NoScatter))
        {
            return impactPoint;
        }

        int spread = targetSizeClass >= FirstLargeSizeClass
            ? LargeTargetSpreadInPixels
            : SmallTargetSpreadInPixels;

        // Draw the vertical component first to keep the random sequence stable.
        int offsetY = shooter.NextRandomBelow(spread * 2) - spread;
        int offsetX = shooter.NextRandomBelow(spread * 2) - spread;
        return new FixedVector2(
            impactPoint.X + Fixed64.FromInt32(offsetX),
            impactPoint.Y + Fixed64.FromInt32(offsetY));
    }
}
