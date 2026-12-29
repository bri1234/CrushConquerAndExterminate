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

/// <summary>Provides takeoff, cruise and landing constants.</summary>
internal static class AircraftFlightRules
{
    /// <summary>The cruise height above the map in world pixels.</summary>
    internal const int CruiseHeightInPixels = 256;

    /// <summary>The height above which an aircraft releases its ground cells.</summary>
    internal const int GroundOccupancyReleaseHeightInPixels = 64;

    /// <summary>The south-east landing and parking angle.</summary>
    internal const byte SouthEastLandingAngle = 0x60;

    /// <summary>The south-west landing and parking angle.</summary>
    internal const byte SouthWestLandingAngle = 0xA0;

    /// <summary>The terrain-group mask of the ground vehicles an aircraft may land next to.</summary>
    /// <remarks>
    /// Aircraft land only where wheeled and tracked vehicles can drive, so the landing
    /// check uses the vehicle terrain group instead of the aircraft's own mask.
    /// </remarks>
    internal const int LandingTerrainMask = 1;

    /// <summary>Gets the cruise height as a fixed-point world coordinate.</summary>
    internal static Fixed64 CruiseHeight { get; } = Fixed64.FromInt32(CruiseHeightInPixels);

    /// <summary>Gets the ground-occupancy release height as a fixed-point world coordinate.</summary>
    internal static Fixed64 GroundOccupancyReleaseHeight
    {
        get;
    } =
        Fixed64.FromInt32(GroundOccupancyReleaseHeightInPixels);

    /// <summary>
    /// Gets the height an aircraft gains during one takeoff tick.
    /// </summary>
    /// <param name="definition">The definition supplying the movement speed.</param>
    /// <returns>The positive climb distance of one tick.</returns>
    internal static Fixed64 GetClimbPerTick(UnitDefinition definition) =>
        Fixed64.FromRaw(GetStepPerTick(definition) * 2);

    /// <summary>
    /// Gets the height an aircraft loses during one landing tick.
    /// </summary>
    /// <param name="definition">The definition supplying the movement speed.</param>
    /// <returns>The positive descent distance of one tick.</returns>
    internal static Fixed64 GetDescentPerTick(UnitDefinition definition)
    {
        long step = GetStepPerTick(definition);
        return Fixed64.FromRaw(checked(step * 2 + step / 2));
    }

    /// <summary>
    /// Gets the parking angle an aircraft turns to before it descends.
    /// </summary>
    /// <param name="bodyAngle">The current clockwise body angle.</param>
    /// <returns>The closer of the two landing angles.</returns>
    internal static byte GetLandingAngle(byte bodyAngle)
    {
        int toSouthEast = Math.Abs(UnitTurning.GetSignedDifference(bodyAngle, SouthEastLandingAngle));
        int toSouthWest = Math.Abs(UnitTurning.GetSignedDifference(bodyAngle, SouthWestLandingAngle));
        return toSouthWest < toSouthEast ? SouthWestLandingAngle : SouthEastLandingAngle;
    }

    /// <summary>
    /// Gets the horizontal fixed-point distance one unit covers during one tick.
    /// </summary>
    /// <param name="definition">The definition supplying the movement speed.</param>
    /// <returns>The raw distance of one tick.</returns>
    private static long GetStepPerTick(UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return UnitMovementTiming.GetStepPerTick(definition.MovementSpeed);
    }
}
