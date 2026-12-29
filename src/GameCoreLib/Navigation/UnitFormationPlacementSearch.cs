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
/// Assigns formation destinations from one shared deterministic candidate sequence.
/// </summary>
internal sealed class UnitFormationPlacementSearch
{
    private readonly GameMap _map;
    private readonly UnitNavigationMap _navigationMap;
    private readonly NavigationCandidateQueue _candidates;
    private readonly int[,] _groundOccupied;
    private readonly Dictionary<PlacementProfile, int> _nextCandidateIndices = [];

    /// <summary>
    /// Creates one placement search for a group movement request.
    /// </summary>
    /// <param name="map">The current deterministic game map.</param>
    /// <param name="requestedCell">The requested formation center.</param>
    /// <param name="selectedUnitIds">The units that will leave their current positions.</param>
    internal UnitFormationPlacementSearch(
        GameMap map,
        Point requestedCell,
        IReadOnlySet<Guid> selectedUnitIds)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(selectedUnitIds);
        _map = map;
        _navigationMap = new UnitNavigationMap(map);
        _candidates = new NavigationCandidateQueue(map, requestedCell);
        _groundOccupied = new int[map.WidthInTiles, map.HeightInTiles];
        ReserveUnselectedUnits(selectedUnitIds);
    }

    /// <summary>
    /// Finds and reserves the nearest available destination for one unit definition.
    /// </summary>
    /// <remarks>
    /// A candidate cell that still has a free sub-cell after the reservation stays the next
    /// candidate of its profile, so up to four sub-cell units share one destination tile
    /// before the search moves outward.
    /// </remarks>
    /// <param name="definition">The movement and footprint definition to place.</param>
    /// <returns>The reserved destination, or no destination when the map has no valid slot.</returns>
    internal UnitFormationPlacement? FindAndReserveDestination(UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        // Aircraft receive a landing cell, so they are placed on the ground layer
        // against the terrain rules of vehicles instead of their own air rules.
        bool isAircraft = definition.MovementType == UnitMovementType.Air;
        var profile = new PlacementProfile(
            isAircraft ? UnitMovementType.Ground : definition.MovementType,
            isAircraft ? AircraftFlightRules.LandingTerrainMask : definition.MovementMask,
            definition.NavigationSizeInTiles,
            definition.FootprintKind);
        int candidateIndex = _nextCandidateIndices.GetValueOrDefault(profile);
        int[,] occupied = _groundOccupied;
        while (_candidates.TryGet(candidateIndex, out Point candidate))
        {
            candidateIndex++;
            bool isAvailable = isAircraft
                ? _navigationMap.IsLandingCellAvailable(definition, candidate)
                : _navigationMap.IsCellPassable(definition, candidate);
            if (!isAvailable || FindFreeSlot(candidate, definition, occupied) is not int slot)
            {
                continue;
            }

            ReserveFootprint(candidate, definition, slot, occupied);
            _nextCandidateIndices[profile] = FindFreeSlot(candidate, definition, occupied) is null
                ? candidateIndex
                : candidateIndex - 1;
            return new UnitFormationPlacement(candidate, slot);
        }

        _nextCandidateIndices[profile] = candidateIndex;
        return null;
    }

    /// <summary>
    /// Reserves the current footprints of mobile units outside the selected group, and the
    /// destinations of those that still drive to another cell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A cruising aircraft holds no cell, so it neither reserves a destination nor keeps
    /// another unit from being placed underneath it.
    /// </para>
    /// <para>
    /// A unit that completes its movement takes its position as its destination, so only a
    /// unit on its way reserves a second footprint. Without it, a group sent to the same point
    /// shortly after another one received the cells the first group was still driving to. Two
    /// units then shared a destination, and the second one stayed blocked beside the first:
    /// computer armies that send their stragglers to the staging point every few seconds jammed
    /// there with dozens of units.
    /// </para>
    /// </remarks>
    /// <param name="selectedUnitIds">The selected unit identifiers to exclude.</param>
    private void ReserveUnselectedUnits(IReadOnlySet<Guid> selectedUnitIds)
    {
        foreach (MobileEntity unit in _map.Entities.OfType<MobileEntity>())
        {
            if (unit.IsDestroyed ||
                unit.IsLoaded ||
                selectedUnitIds.Contains(unit.Id) ||
                !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition) ||
                !UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            Point cell = UnitNavigationGrid.GetCell(unit.Position);
            ReserveFootprint(cell, definition, UnitSubCell.GetSlot(unit.Position), _groundOccupied);

            Point destinationCell = UnitNavigationGrid.GetCell(unit.Destination);
            if (destinationCell != cell)
            {
                ReserveFootprint(
                    destinationCell,
                    definition,
                    UnitSubCell.GetSlot(unit.Destination),
                    _groundOccupied);
            }
        }
    }

    /// <summary>
    /// Finds the sub-cell a prospective footprint can still take.
    /// </summary>
    /// <param name="anchor">The prospective anchor cell.</param>
    /// <param name="definition">The footprint definition to place.</param>
    /// <param name="occupied">The ground occupancy grid.</param>
    /// <returns>The free sub-cell slot, or no slot when the footprint is blocked.</returns>
    private static int? FindFreeSlot(Point anchor, UnitDefinition definition, int[,] occupied)
    {
        if (definition.FootprintKind == UnitFootprintKind.SubCell)
        {
            int slot = UnitSubCell.SelectFreeSlot(occupied[anchor.X, anchor.Y]);
            return slot == UnitSubCell.NoFreeSlot ? null : slot;
        }

        foreach ((Point cell, int _) in
            UnitOccupancyFootprint.EnumerateTiles(definition, anchor, 0))
        {
            if (occupied[cell.X, cell.Y] != 0)
            {
                return null;
            }
        }

        return 0;
    }

    /// <summary>
    /// Marks one footprint as occupied while clipping existing units to the map bounds.
    /// </summary>
    /// <param name="anchor">The reserved anchor cell.</param>
    /// <param name="definition">The reserved footprint definition.</param>
    /// <param name="slot">The reserved sub-cell slot, which whole-tile units ignore.</param>
    /// <param name="occupied">The ground occupancy grid.</param>
    private static void ReserveFootprint(
        Point anchor,
        UnitDefinition definition,
        int slot,
        int[,] occupied)
    {
        foreach ((Point cell, int occupiedMask) in
            UnitOccupancyFootprint.EnumerateTiles(definition, anchor, slot))
        {
            if (IsInsideGrid(cell.X, cell.Y, occupied))
            {
                occupied[cell.X, cell.Y] |= occupiedMask;
            }
        }
    }

    /// <summary>
    /// Gets whether one cell lies inside an occupancy grid.
    /// </summary>
    /// <param name="column">The cell column.</param>
    /// <param name="row">The cell row.</param>
    /// <param name="occupied">The occupancy grid to test against.</param>
    /// <returns>Whether the cell can be addressed.</returns>
    private static bool IsInsideGrid(int column, int row, int[,] occupied) =>
        (uint)column < (uint)occupied.GetLength(0) &&
        (uint)row < (uint)occupied.GetLength(1);

    /// <summary>
    /// Identifies definitions with identical formation-placement behavior.
    /// </summary>
    /// <param name="MovementType">The air or ground movement type.</param>
    /// <param name="MovementMask">The accepted terrain groups.</param>
    /// <param name="SizeInTiles">The square navigation footprint size.</param>
    /// <param name="FootprintKind">The granularity at which the footprint blocks tiles.</param>
    private readonly record struct PlacementProfile(
        UnitMovementType MovementType,
        int MovementMask,
        int SizeInTiles,
        UnitFootprintKind FootprintKind);
}
