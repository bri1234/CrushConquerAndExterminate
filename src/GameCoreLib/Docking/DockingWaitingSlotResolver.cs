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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Docking;

/// <summary>
/// Resolves deterministic waiting positions for units queued at a docking structure.
/// </summary>
internal sealed class DockingWaitingSlotResolver
{
    /// <summary>The first ring outside the building rectangle that may hold a waiting unit.</summary>
    private const int MinimumRingDistance = 1;

    /// <summary>The last ring searched before a unit stops where it stands.</summary>
    private const int MaximumRingDistance = 6;

    private readonly GameMap _map;
    private readonly UnitNavigationMap _navigationMap;
    private List<(Guid Id, Point[] Cells)>? _mobileOccupancy;

    /// <summary>
    /// Creates a waiting slot resolver for one current map state.
    /// </summary>
    /// <param name="map">The map containing terrain, structures, and units.</param>
    internal DockingWaitingSlotResolver(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _navigationMap = new UnitNavigationMap(map);
    }

    /// <summary>
    /// Resolves the waiting position of one queued unit.
    /// </summary>
    /// <param name="unit">The queued unit.</param>
    /// <param name="structure">The structure the unit waits for.</param>
    /// <param name="positions">The resolved docking geometry of the structure.</param>
    /// <param name="slotIndex">The zero-based place of the unit in the waiting queue.</param>
    /// <param name="ignoredUnitIds">Units whose current cells do not block a slot.</param>
    /// <returns>The waiting position, or <see langword="null"/> when the map offers none.</returns>
    internal FixedVector2? Resolve(
        MobileEntity unit,
        Building structure,
        DockingPositions positions,
        int slotIndex,
        IReadOnlySet<Guid> ignoredUnitIds)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(ignoredUnitIds);
        ArgumentOutOfRangeException.ThrowIfNegative(slotIndex);
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        Rectangle keepClear = GetKeepClearBounds(positions);
        HashSet<Point> occupiedCells = GetOccupiedCells(unit.Id, ignoredUnitIds);
        Point anchor = UnitNavigationGrid.GetContainingCell(structure.Position);
        Rectangle structureBounds = BuildingDefinitionCatalog.Get(structure.DefinitionId)
            .Footprint.GetTileBounds(anchor.X, anchor.Y);
        Point approachCell = UnitNavigationGrid.GetCell(positions.ApproachPosition);
        var candidates = new List<(int Distance, int Row, int Column)>();
        for (int distance = MinimumRingDistance; distance <= MaximumRingDistance; distance++)
        {
            foreach (Point candidate in EnumerateRing(structureBounds, distance))
            {
                Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
                    candidate,
                    definition.NavigationSizeInTiles);
                if (footprint.Intersects(keepClear) ||
                    !_navigationMap.IsCellPassable(definition, candidate, occupiedCells))
                {
                    continue;
                }

                candidates.Add((
                    Math.Abs(candidate.X - approachCell.X) + Math.Abs(candidate.Y - approachCell.Y),
                    candidate.Y,
                    candidate.X));
            }
        }

        if (slotIndex >= candidates.Count)
        {
            return null;
        }

        // The queue lines up towards the entrance: the head takes the closest free cell, every
        // further unit the next one behind it.
        (int _, int row, int column) = candidates
            .OrderBy(candidate => candidate.Distance)
            .ThenBy(candidate => candidate.Row)
            .ThenBy(candidate => candidate.Column)
            .ElementAt(slotIndex);
        return UnitNavigationGrid.GetWorldPosition(new Point(column, row));
    }

    /// <summary>
    /// Gets whether a unit currently stands in the entrance area of a structure.
    /// </summary>
    /// <param name="unit">The unit to test.</param>
    /// <param name="positions">The resolved docking geometry of the structure.</param>
    /// <returns>Whether the unit occupies a cell the next docking unit needs.</returns>
    internal static bool IsBlockingEntrance(MobileEntity unit, DockingPositions positions)
    {
        ArgumentNullException.ThrowIfNull(unit);
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            UnitNavigationGrid.GetCell(unit.Position),
            UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles);
        return footprint.Intersects(GetKeepClearBounds(positions));
    }

    /// <summary>
    /// Gets the cells that must stay free so the entrance of a structure stays usable.
    /// </summary>
    /// <remarks>
    /// The rectangle spans the approach cell and the docking cell and grows by one cell in every
    /// direction. That covers the scripted straight docking lane between both cells as well as the
    /// cells a unit needs to turn onto the approach cell.
    /// </remarks>
    /// <param name="positions">The resolved docking geometry.</param>
    /// <returns>The keep-clear rectangle in map tiles.</returns>
    private static Rectangle GetKeepClearBounds(DockingPositions positions)
    {
        Point approachCell = UnitNavigationGrid.GetCell(positions.ApproachPosition);
        Point dockCell = UnitNavigationGrid.GetCell(positions.DockPosition);
        int left = Math.Min(approachCell.X, dockCell.X) - 1;
        int top = Math.Min(approachCell.Y, dockCell.Y) - 1;
        int right = Math.Max(approachCell.X, dockCell.X) + 1;
        int bottom = Math.Max(approachCell.Y, dockCell.Y) + 1;
        return new Rectangle(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>
    /// Enumerates one rectangular distance ring in stable row-major order.
    /// </summary>
    /// <param name="bounds">The central building rectangle.</param>
    /// <param name="distance">The positive distance from the rectangle.</param>
    /// <returns>In-map cells on the requested ring outside the rectangle.</returns>
    private IEnumerable<Point> EnumerateRing(Rectangle bounds, int distance)
    {
        int left = bounds.Left - distance;
        int top = bounds.Top - distance;
        int right = bounds.Right - 1 + distance;
        int bottom = bounds.Bottom - 1 + distance;
        for (int row = Math.Max(0, top); row <= Math.Min(_map.HeightInTiles - 1, bottom); row++)
        {
            for (int column = Math.Max(0, left);
                 column <= Math.Min(_map.WidthInTiles - 1, right);
                 column++)
            {
                if (column == left || column == right || row == top || row == bottom)
                {
                    yield return new Point(column, row);
                }
            }
        }
    }

    /// <summary>
    /// Collects the cells other units occupy, ignoring the units queued at the same structure.
    /// </summary>
    /// <param name="unitId">The unit looking for a slot.</param>
    /// <param name="ignoredUnitIds">Units whose cells do not block a slot.</param>
    /// <returns>The blocked cells for this search.</returns>
    private HashSet<Point> GetOccupiedCells(Guid unitId, IReadOnlySet<Guid> ignoredUnitIds)
    {
        _mobileOccupancy ??= _map.Entities.OfType<MobileEntity>()
            .Where(unit => !unit.IsDestroyed &&
                !unit.IsLoaded &&
                UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? _))
            .Select(unit => (
                unit.Id,
                Cells: UnitOccupancyFootprint
                    .EnumerateTiles(UnitDefinitionCatalog.Get(unit.DefinitionId), unit.Position)
                    .Select(entry => entry.Cell)
                    .ToArray()))
            .ToList();
        var occupiedCells = new HashSet<Point>();
        foreach ((Guid id, Point[] cells) in _mobileOccupancy)
        {
            if (id == unitId || ignoredUnitIds.Contains(id))
            {
                continue;
            }

            foreach (Point cell in cells)
            {
                occupiedCells.Add(cell);
            }
        }

        return occupiedCells;
    }
}
