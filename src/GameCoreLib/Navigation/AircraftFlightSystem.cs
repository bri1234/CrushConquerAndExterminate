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
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Advances the deterministic takeoff, cruise, and landing cycle of every aircraft.
/// </summary>
/// <remarks>
/// The system runs before the movement system so that only cruising aircraft translate:
/// a parked aircraft first climbs to its cruise height, and an arriving aircraft aligns
/// with a landing approach before it descends onto its destination cell.
/// </remarks>
internal sealed class AircraftFlightSystem
{
    private readonly GameMap _map;

    /// <summary>
    /// Creates a flight system for one gameplay map.
    /// </summary>
    /// <param name="map">The map whose aircraft are advanced.</param>
    internal AircraftFlightSystem(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Advances every living aircraft by one simulation tick.
    /// </summary>
    internal void AdvanceTick()
    {
        foreach (Aircraft aircraft in _map.Entities
            .OfType<Aircraft>()
            .Where(aircraft => aircraft.HitPoints > 0 &&
                UnitDefinitionCatalog.TryGet(aircraft.DefinitionId, out _))
            .OrderBy(aircraft => aircraft.Id)
            .ToArray())
        {
            Advance(aircraft, UnitDefinitionCatalog.Get(aircraft.DefinitionId));
            aircraft.AdvanceFlightStateTick();
        }
    }

    /// <summary>
    /// Advances one aircraft through its current stage of the flight cycle.
    /// </summary>
    /// <param name="aircraft">The aircraft to advance.</param>
    /// <param name="definition">The aircraft's movement definition.</param>
    private void Advance(Aircraft aircraft, UnitDefinition definition)
    {
        switch (aircraft.FlightState)
        {
            case AircraftFlightState.Parked:
                if (aircraft.Sortie is { ReloadTicks: > 0 } servicing)
                {
                    servicing.Reload();
                    break;
                }

                if (HasPendingMovement(aircraft))
                {
                    if (aircraft.Sortie is { } sortie)
                    {
                        sortie.Home = aircraft.Position;
                    }

                    aircraft.EnterFlightState(AircraftFlightState.TakingOff);
                }

                break;

            case AircraftFlightState.TakingOff:
                Climb(aircraft, definition);
                break;

            case AircraftFlightState.Flying:
                if (!HasPendingMovement(aircraft) && aircraft.PendingActionKind is null)
                {
                    BeginLanding(aircraft, definition);
                }

                break;

            case AircraftFlightState.Landing:
                if (HasPendingMovement(aircraft))
                {
                    aircraft.EnterFlightState(AircraftFlightState.TakingOff);
                    break;
                }

                Descend(aircraft, definition);
                break;

            default:
                throw new InvalidOperationException(
                    $"Aircraft {aircraft.Id} has unsupported flight state {aircraft.FlightState}.");
        }
    }

    /// <summary>
    /// Gets whether an aircraft still has to reach a requested destination.
    /// </summary>
    /// <param name="aircraft">The aircraft to inspect.</param>
    /// <returns>Whether the aircraft must translate before it can rest.</returns>
    private static bool HasPendingMovement(Aircraft aircraft) =>
        aircraft.Destination != aircraft.Position;

    /// <summary>
    /// Climbs one tick toward the cruise height and starts cruising once it is reached.
    /// </summary>
    /// <param name="aircraft">The climbing aircraft.</param>
    /// <param name="definition">The aircraft's movement definition.</param>
    private static void Climb(Aircraft aircraft, UnitDefinition definition)
    {
        Fixed64 height = aircraft.Height + AircraftFlightRules.GetClimbPerTick(definition);
        if (height >= AircraftFlightRules.CruiseHeight)
        {
            aircraft.Height = AircraftFlightRules.CruiseHeight;
            aircraft.EnterFlightState(AircraftFlightState.Flying);
            return;
        }

        aircraft.Height = height;
    }

    /// <summary>
    /// Claims the landing cells of an arrived aircraft and starts its descent.
    /// </summary>
    /// <param name="aircraft">The arrived aircraft.</param>
    /// <param name="definition">The aircraft's movement definition.</param>
    private void BeginLanding(Aircraft aircraft, UnitDefinition definition)
    {
        Point? landingCell = AircraftLandingSiteResolver.Resolve(
            _map,
            definition,
            UnitNavigationGrid.GetCell(aircraft.Position),
            aircraft.Id);
        if (landingCell is not Point cell)
        {
            // No cell inside the search radius permits landing, so the aircraft cruises on.
            return;
        }

        FixedVector2 landingPosition = UnitNavigationGrid.GetWorldPosition(cell);
        // A map can place a bomber between grid anchors. Keep that exact spot if its cell is free.
        bool atHome = aircraft.Sortie is { Returning: true } sortie &&
            aircraft.Position == sortie.Home && cell == UnitNavigationGrid.GetCell(sortie.Home);
        if (!atHome && landingPosition != aircraft.Position)
        {
            aircraft.AssignDestination(landingPosition);
            return;
        }

        aircraft.CompleteMovement();
        aircraft.EnterFlightState(AircraftFlightState.Landing);
    }

    /// <summary>
    /// Aligns with a landing approach and then descends one tick onto the ground.
    /// </summary>
    /// <param name="aircraft">The descending aircraft.</param>
    /// <param name="definition">The aircraft's movement definition.</param>
    private static void Descend(Aircraft aircraft, UnitDefinition definition)
    {
        byte landingAngle = AircraftFlightRules.GetLandingAngle(aircraft.BodyAngle);
        if (aircraft.BodyAngle != landingAngle)
        {
            aircraft.ApplyRotation(UnitTurning.StepToward(
                aircraft.BodyAngle,
                landingAngle,
                UnitTurning.GetAnglePerTick(definition)));
            return;
        }

        Fixed64 height = aircraft.Height - AircraftFlightRules.GetDescentPerTick(definition);
        if (height <= Fixed64.Zero)
        {
            aircraft.Height = Fixed64.Zero;
            aircraft.StopMovement();
            aircraft.EnterFlightState(AircraftFlightState.Parked);
            aircraft.Sortie?.Land();
            return;
        }

        aircraft.Height = height;
    }
}
