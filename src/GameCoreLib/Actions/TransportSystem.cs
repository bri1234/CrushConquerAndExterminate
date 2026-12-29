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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Actions;

/// <summary>
/// Carries units in the transport assembly of a modular vehicle and in an air transport.
/// </summary>
public sealed class TransportSystem
{
    private readonly GameMap _map;

    /// <summary>
    /// Creates a transport pass for one map.
    /// </summary>
    /// <param name="map">The map holding the transporters and their passengers.</param>
    public TransportSystem(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Gets how many places one unit offers.
    /// </summary>
    /// <param name="transporter">The unit to inspect.</param>
    /// <returns>
    /// Five or ten for a transport assembly, ten for an air transport, zero for anything else.
    /// </returns>
    public static int GetCapacity(MobileEntity transporter)
    {
        ArgumentNullException.ThrowIfNull(transporter);
        if (CombatLoadoutResolver.TryGetUpperAssembly(
                transporter,
                out PrototypeWeaponDefinition? assembly))
        {
            return assembly.TransportCapacity;
        }

        return UnitDefinitionCatalog.TryGet(
            transporter.DefinitionId,
            out UnitDefinition? definition)
            ? definition.TransportCapacity
            : 0;
    }

    /// <summary>
    /// Determines whether one transporter can take somebody aboard or let somebody out now.
    /// </summary>
    /// <param name="transporter">The carrier to inspect.</param>
    /// <returns><see langword="true"/> while the carrier stands on the ground.</returns>
    public static bool IsReadyToTransfer(MobileEntity transporter)
    {
        ArgumentNullException.ThrowIfNull(transporter);
        return transporter is not Aircraft aircraft ||
            aircraft.FlightState == AircraftFlightState.Parked;
    }

    /// <summary>
    /// Gets how many places one unit still has free.
    /// </summary>
    /// <param name="map">The map holding the passengers.</param>
    /// <param name="transporter">The unit to inspect.</param>
    /// <returns>The remaining capacity, never below zero.</returns>
    public static int GetFreeCapacity(GameMap map, MobileEntity transporter)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(transporter);
        int capacity = GetCapacity(transporter);
        int usedCapacity = 0;
        foreach (GameEntity entity in map.Entities)
        {
            if (entity is MobileEntity passenger &&
                !passenger.IsDestroyed && passenger.ContainerEntityId == transporter.Id)
            {
                usedCapacity = checked(usedCapacity + GetTransportCost(passenger));
            }
        }

        return capacity - usedCapacity;
    }

    /// <summary>
    /// Gets the units one transporter carries, in a reproducible order.
    /// </summary>
    /// <param name="map">The map holding the passengers.</param>
    /// <param name="transporter">The carrier to inspect.</param>
    /// <returns>The passengers ordered by identifier.</returns>
    public static IReadOnlyList<MobileEntity> GetPassengers(
        GameMap map,
        MobileEntity transporter)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(transporter);
        return map.Entities
            .OfType<MobileEntity>()
            .Where(unit => !unit.IsDestroyed && unit.ContainerEntityId == transporter.Id)
            .OrderBy(unit => unit.Id)
            .ToArray();
    }

    /// <summary>
    /// Gets how many places one unit takes up as a passenger.
    /// </summary>
    /// <param name="passenger">The prospective passenger.</param>
    /// <returns>The number of places, or <see cref="int.MaxValue"/> when it cannot ride.</returns>
    public static int GetTransportCost(MobileEntity passenger)
    {
        ArgumentNullException.ThrowIfNull(passenger);
        return UnitDefinitionCatalog.TryGet(
            passenger.DefinitionId,
            out UnitDefinition? definition)
            ? definition.TransportCost
            : int.MaxValue;
    }

    /// <summary>
    /// Determines whether one unit could take another aboard.
    /// </summary>
    /// <param name="map">The map holding both units.</param>
    /// <param name="transporter">The prospective carrier.</param>
    /// <param name="passenger">The prospective passenger.</param>
    /// <returns><see langword="true"/> when owner, room and state all allow it.</returns>
    public static bool CanCarry(GameMap map, MobileEntity transporter, MobileEntity passenger)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(transporter);
        ArgumentNullException.ThrowIfNull(passenger);
        return transporter != passenger &&
            !transporter.IsDestroyed &&
            !passenger.IsDestroyed &&
            !transporter.IsLoaded &&
            !passenger.IsLoaded &&
            transporter.OwnerId == passenger.OwnerId &&
            passenger is not Aircraft &&
            GetTransportCost(passenger) <= GetFreeCapacity(map, transporter);
    }

    /// <summary>
    /// Advances every unload request and every boarding order by one simulation tick.
    /// </summary>
    /// <remarks>
    /// Unloading runs first so that a transporter which touched down this tick is empty before
    /// anybody waiting outside climbs back in.
    /// </remarks>
    public void AdvanceTick()
    {
        AdvanceRequestedUnloads();
        foreach (MobileEntity passenger in _map.Entities
            .OfType<MobileEntity>()
            .Where(unit =>
                !unit.IsDestroyed &&
                unit.PendingActionKind == UnitActionKind.EnterTransport)
            .OrderBy(unit => unit.Id)
            .ToArray())
        {
            AdvanceBoarding(passenger);
        }
    }

    /// <summary>
    /// Empties every transporter that was told to unload and can do it now.
    /// </summary>
    private void AdvanceRequestedUnloads()
    {
        foreach (MobileEntity transporter in _map.Entities
            .OfType<MobileEntity>()
            .Where(unit => unit.IsUnloadRequested)
            .OrderBy(unit => unit.Id)
            .ToArray())
        {
            if (transporter.IsDestroyed || GetPassengers(_map, transporter).Count == 0)
            {
                transporter.ClearUnloadRequest();
                continue;
            }

            if (!IsReadyToTransfer(transporter))
            {
                continue;
            }

            Unload(transporter);
            transporter.ClearUnloadRequest();
        }
    }

    /// <summary>
    /// Puts every passenger of one transporter back on the map.
    /// </summary>
    /// <param name="transporter">The transporter to empty.</param>
    /// <returns>The number of units that found a place to stand.</returns>
    public int Unload(MobileEntity transporter)
    {
        ArgumentNullException.ThrowIfNull(transporter);
        var resolver = new UnitSpawnPositionResolver(_map);
        EntityFootprint.TryGetTileBounds(transporter, out Rectangle bounds);
        int unloaded = 0;
        foreach (MobileEntity passenger in GetPassengers(_map, transporter))
        {
            if (!UnitDefinitionCatalog.TryGet(
                    passenger.DefinitionId,
                    out UnitDefinition? definition) ||
                resolver.FindNearestFreePosition(definition, bounds, transporter.Position)
                    is not FixedVector2 position)
            {
                continue;
            }

            // The passenger kept the destination it had when it boarded, which is where it
            // stood before its carrier drove or flew off. Setting it down without clearing that
            // destination would send it straight back there, so it is placed and stopped.
            passenger.SetContainerEntityId(null);
            passenger.PlaceAt(position);
            passenger.CompleteMovement();
            unloaded++;
        }

        return unloaded;
    }

    /// <summary>
    /// Advances the boarding order of one unit.
    /// </summary>
    /// <param name="passenger">The unit carrying the boarding order.</param>
    private void AdvanceBoarding(MobileEntity passenger)
    {
        if (passenger.TargetEntityId is not Guid transporterId ||
            !_map.TryGetEntity(transporterId, out GameEntity? target) ||
            target is not MobileEntity transporter ||
            !CanCarry(_map, transporter, passenger))
        {
            passenger.CancelActionAndMovement();
            return;
        }

        // Keep approaching until the carrier can accept the passenger.
        if (!IsReadyToTransfer(transporter) ||
            !EntityFootprint.AreAdjacent(passenger, transporter))
        {
            passenger.UpdateActionDestination(transporter.Position);
            return;
        }

        // Boarding takes the passenger out of the world: it keeps its entry on the map so that
        // save, snapshot and the death of its carrier still see it, but IsLoaded takes it out of
        // movement, sight, collision, targeting and drawing.
        passenger.CancelActionAndMovement();
        passenger.SetContainerEntityId(transporter.Id);
    }
}
