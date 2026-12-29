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

using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Provides the deterministic body-rotation rules shared by all mobile entities.
/// </summary>
internal static class UnitTurning
{
    /// <summary>The number of eight-bit angle units in one complete revolution.</summary>
    internal const int AngleUnitsPerRevolution = 256;

    /// <summary>
    /// The largest heading deviation a ground unit tolerates while it translates.
    /// </summary>
    internal const int MaximumMovementDeviation = 32;

    /// <summary>
    /// The world-pixel radius within which an aircraft captures its current waypoint.
    /// </summary>
    /// <remarks>
    /// The radius exceeds the constant turn radius of
    /// <see cref="RotationArcInPixels"/> / 2 pi so an aircraft always converges on its
    /// waypoint instead of orbiting it forever.
    /// </remarks>
    internal const int AircraftWaypointCaptureInPixels = 16;

    /// <summary>
    /// The movement distance in world pixels consumed by one complete body rotation.
    /// </summary>
    /// <remarks>
    /// Rotation is treated as a movement: a unit turns exactly as fast as it travels,
    /// so this single constant tunes the turn rate and turn radius of every unit.
    /// </remarks>
    private const int RotationArcInPixels = 64;

    /// <summary>
    /// Gets the body rotation of one unit definition in angle units per simulation tick.
    /// </summary>
    /// <param name="definition">The definition supplying the movement speed.</param>
    /// <returns>The positive rotation applied during one tick.</returns>
    internal static int GetAnglePerTick(UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        int anglePerTick = definition.MovementSpeed * AngleUnitsPerRevolution /
            (GameRules.TicksPerSecond * RotationArcInPixels);
        return Math.Max(1, anglePerTick);
    }

    /// <summary>
    /// Gets the shortest signed rotation from one angle to another.
    /// </summary>
    /// <param name="current">The current clockwise angle.</param>
    /// <param name="target">The requested clockwise angle.</param>
    /// <returns>The signed difference in the range -128 to 128.</returns>
    internal static int GetSignedDifference(byte current, byte target)
    {
        int clockwise = (byte)((target - current) & 0xFF);
        return clockwise <= AngleUnitsPerRevolution / 2
            ? clockwise
            : clockwise - AngleUnitsPerRevolution;
    }

    /// <summary>
    /// Rotates one angle toward a target by at most the supplied rotation.
    /// </summary>
    /// <param name="current">The current clockwise angle.</param>
    /// <param name="target">The requested clockwise angle.</param>
    /// <param name="anglePerTick">The positive rotation available in one tick.</param>
    /// <returns>The angle after one rotation step.</returns>
    internal static byte StepToward(byte current, byte target, int anglePerTick)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(anglePerTick);
        int difference = GetSignedDifference(current, target);
        return (byte)((current + Math.Clamp(difference, -anglePerTick, anglePerTick)) & 0xFF);
    }
}
