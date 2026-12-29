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
/// Builds the jagged polyline a beam weapon is drawn as.
/// </summary>
/// <remarks>
/// The four beam weapons have no projectile sprite at all; nothing for them exists in the
/// sprite archive. Their visible shot is a run of line segments generated at firing time,
/// which is why it belongs to the simulation: it consumes random numbers, and every peer has
/// to draw the same bolt.
/// </remarks>
public static class BeamGeometry
{
    /// <summary>The number of segments used for a short shot.</summary>
    public const int ShortSegmentCount = 4;

    /// <summary>The number of segments used for a long shot.</summary>
    public const int LongSegmentCount = 10;

    /// <summary>The distance in pixels above which a shot counts as long.</summary>
    public const int LongShotDistanceInPixels = 64;

    /// <summary>The shortest segment the generator produces, in pixels.</summary>
    private const int MinimumSegmentLengthInPixels = 2;

    /// <summary>
    /// Builds the nodes of one beam from the shooter to its target.
    /// </summary>
    /// <param name="shooter">The firing entity, whose stream provides the jitter.</param>
    /// <param name="from">The position the beam starts at.</param>
    /// <param name="to">The position the beam ends at.</param>
    /// <returns>The nodes in travel order, ending exactly on <paramref name="to"/>.</returns>
    public static FixedVector2[] CreateNodes(GameEntity shooter, FixedVector2 from, FixedVector2 to)
    {
        ArgumentNullException.ThrowIfNull(shooter);

        int distance = CombatGeometry.DistanceInPixels(from, to);
        int segments = distance < LongShotDistanceInPixels ? ShortSegmentCount : LongSegmentCount;
        int segmentLength = Math.Max(MinimumSegmentLengthInPixels, distance / segments);
        int amplitude = segmentLength / 4;

        long deltaX = CombatGeometry.ToWorldUnits(to.X - from.X);
        long deltaY = CombatGeometry.ToWorldUnits(to.Y - from.Y);
        long length = IntegerMath.Sqrt((deltaX * deltaX) + (deltaY * deltaY));

        var nodes = new FixedVector2[segments];
        for (int index = 1; index < segments; index++)
        {
            long alongX = from.X.RawValue + ((to.X.RawValue - from.X.RawValue) * index / segments);
            long alongY = from.Y.RawValue + ((to.Y.RawValue - from.Y.RawValue) * index / segments);
            int kink = amplitude > 0 ? shooter.NextRandomSigned(amplitude) : 0;
            if (length == 0 || kink == 0)
            {
                nodes[index - 1] = FixedVector2.FromRaw(alongX, alongY);
                continue;
            }

            // The normal of the beam axis, scaled to the drawn offset.
            long offsetX = -deltaY * kink * CombatGeometry.WorldUnitsPerPixel / length;
            long offsetY = deltaX * kink * CombatGeometry.WorldUnitsPerPixel / length;
            nodes[index - 1] = FixedVector2.FromRaw(
                alongX + CombatGeometry.FromWorldUnits(offsetX),
                alongY + CombatGeometry.FromWorldUnits(offsetY));
        }

        // The last node is the target itself, so the blast goes off where it was aimed.
        nodes[segments - 1] = to;
        return nodes;
    }
}
