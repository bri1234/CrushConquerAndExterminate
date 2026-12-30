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

namespace GameCoreLib.Entity;

/// <summary>
/// Represents an aircraft in the game world.
/// </summary>
public sealed class Aircraft : MobileEntity
{
    private Fixed64 _height;

    /// <summary>Gets the bomb racks and return point of a bomber, or null for other aircraft.</summary>
    internal BomberSortie? Sortie { get; }

    /// <summary>
    /// Gets the current non-negative height above the map in world pixels.
    /// </summary>
    /// <remarks>
    /// Zero represents a landed aircraft. The height is advanced exclusively by the
    /// flight system, which keeps it consistent with <see cref="FlightState"/>.
    /// </remarks>
    public Fixed64 Height
    {
        get => _height;
        internal set
        {
            if (value < Fixed64.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    "Aircraft height cannot be negative.");
            }

            _height = value;
        }
    }

    /// <summary>
    /// Gets the current stage of the flight cycle.
    /// </summary>
    public AircraftFlightState FlightState { get; private set; } = AircraftFlightState.Parked;

    /// <summary>
    /// Gets the number of completed simulation ticks spent in <see cref="FlightState"/>.
    /// </summary>
    /// <remarks>
    /// The counter drives the one-shot takeoff and landing animations, which must not
    /// restart while their state is active.
    /// </remarks>
    public int FlightStateElapsedTicks
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the aircraft has left its ground cell.
    /// </summary>
    public bool IsAirborne => FlightState != AircraftFlightState.Parked;

    /// <summary>
    /// Creates an aircraft with full hit points.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="definitionId">The stable source unit-definition identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    public Aircraft(
        FixedVector2 position,
        int maximumHitPoints,
        int ownerId,
        int definitionId,
        int spriteId)
        : base(position, maximumHitPoints, ownerId, definitionId, spriteId)
    {
        if (definitionId is 127 or 128 or 129)
        {
            Sortie = new BomberSortie(position);
        }
    }

    /// <summary>
    /// Creates a legacy aircraft whose definition identifier is zero.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    public Aircraft(FixedVector2 position, int maximumHitPoints, int ownerId, int spriteId)
        : this(position, maximumHitPoints, ownerId, 0, spriteId)
    {
    }

    /// <summary>
    /// Enters a new stage of the flight cycle and restarts its animation clock.
    /// </summary>
    /// <param name="state">The stage entered during this tick.</param>
    internal void EnterFlightState(AircraftFlightState state)
    {
        if (!Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        if (FlightState == state)
        {
            return;
        }

        FlightState = state;
        FlightStateElapsedTicks = 0;
    }

    /// <summary>
    /// Counts one completed simulation tick of the current flight stage.
    /// </summary>
    internal void AdvanceFlightStateTick() =>
        FlightStateElapsedTicks = checked(FlightStateElapsedTicks + 1);

    /// <summary>
    /// Restores persisted flight state without running any transition.
    /// </summary>
    /// <param name="state">The persisted flight stage.</param>
    /// <param name="height">The persisted non-negative height in world pixels.</param>
    /// <param name="flightStateElapsedTicks">The persisted non-negative stage tick count.</param>
    internal void RestoreFlightState(
        AircraftFlightState state,
        Fixed64 height,
        int flightStateElapsedTicks)
    {
        if (!Enum.IsDefined(state))
        {
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(flightStateElapsedTicks);
        Height = height;
        FlightState = state;
        FlightStateElapsedTicks = flightStateElapsedTicks;
    }
}
