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
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Resolves whether a mobile entity currently blocks the ground cells it covers.
/// </summary>
internal static class UnitOccupancyLayerResolver
{
    /// <summary>
    /// Gets whether one unit blocks the ground cells of its footprint in its current state.
    /// </summary>
    /// <param name="unit">The unit whose current occupancy is requested.</param>
    /// <param name="definition">The unit's movement definition.</param>
    /// <returns>Whether the unit currently occupies ground cells.</returns>
    internal static bool OccupiesGround(MobileEntity unit, UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(definition);
        return unit is not Aircraft aircraft || OccupiesGround(aircraft);
    }

    /// <summary>
    /// Gets whether one aircraft blocks the ground cells of its footprint.
    /// </summary>
    /// <param name="aircraft">The aircraft whose current occupancy is requested.</param>
    /// <returns>Whether the aircraft rests on, climbs from, or descends onto its cells.</returns>
    private static bool OccupiesGround(Aircraft aircraft) => aircraft.FlightState switch
    {
        AircraftFlightState.Parked => true,
        AircraftFlightState.TakingOff =>
            aircraft.Height < AircraftFlightRules.GroundOccupancyReleaseHeight,
        AircraftFlightState.Flying => false,
        AircraftFlightState.Landing => true,
        _ => throw new InvalidOperationException(
            $"Aircraft {aircraft.Id} has unsupported flight state {aircraft.FlightState}."),
    };
}
