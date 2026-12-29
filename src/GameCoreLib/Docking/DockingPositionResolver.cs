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
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameCoreLib.Docking;

/// <summary>
/// Resolves the approach cell and the scripted docking point of a docking structure.
/// </summary>
internal sealed class DockingPositionResolver
{
    private readonly GameMap _map;
    private readonly UnitNavigationMap _navigationMap;

    /// <summary>
    /// Creates a docking resolver for one current gameplay map.
    /// </summary>
    /// <param name="map">The map containing terrain and structure obstacles.</param>
    internal DockingPositionResolver(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _navigationMap = new UnitNavigationMap(map);
    }

    /// <summary>
    /// Finds the deterministic reachable docking positions for a docking structure.
    /// </summary>
    /// <param name="unit">The unit whose movement definition is used.</param>
    /// <param name="structure">The destination structure.</param>
    /// <param name="positions">Receives the approach and docking positions.</param>
    /// <returns>Whether the configured approach cell is statically passable and reachable.</returns>
    internal bool TryResolve(
        MobileEntity unit,
        Building structure,
        out DockingPositions positions)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(structure);
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        if (!TryCreatePositions(definition, structure, out positions))
        {
            return false;
        }

        Point approachCell = UnitNavigationGrid.GetCell(positions.ApproachPosition);
        return _navigationMap.IsCellPassable(definition, approachCell) &&
            _navigationMap.IsReachable(
                definition,
                UnitNavigationGrid.GetCell(unit.Position),
                approachCell);
    }

    /// <summary>
    /// Resolves docking geometry for a unit that already owns the target reservation.
    /// </summary>
    /// <param name="unit">The unit whose definition resolves the approach footprint.</param>
    /// <param name="structure">The retained target structure.</param>
    /// <param name="positions">Receives the approach and docking positions.</param>
    /// <returns>Whether the configured geometry is valid on the current map.</returns>
    internal bool TryResolveActiveTarget(
        MobileEntity unit,
        Building structure,
        out DockingPositions positions)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(structure);
        return TryCreatePositions(
            UnitDefinitionCatalog.Get(unit.DefinitionId),
            structure,
            out positions);
    }

    /// <summary>
    /// Converts the configured entrance into validated world positions.
    /// </summary>
    /// <param name="definition">The unit definition sizing the approach footprint.</param>
    /// <param name="structure">The target structure.</param>
    /// <param name="positions">Receives the resolved positions.</param>
    /// <returns>Whether both positions lie inside the map.</returns>
    private bool TryCreatePositions(
        UnitDefinition definition,
        Building structure,
        out DockingPositions positions)
    {
        DockingProfile profile = DockingProfileCatalog.Get(structure.DefinitionId);
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(structure.DefinitionId).Footprint;
        Point anchor = UnitNavigationGrid.GetContainingCell(structure.Position);
        Point approachCell = new(
            checked(anchor.X + profile.ApproachTileOffset.X),
            checked(anchor.Y + profile.ApproachTileOffset.Y));
        Rectangle approachFootprint = UnitNavigationGrid.GetFootprintBounds(
            approachCell,
            definition.NavigationSizeInTiles);

        // Docking offsets are relative to the aligned building anchor.
        int anchorOffsetX = definition.NavigationSizeInTiles % 2 == 0
            ? 0
            : MapTile.WidthInPixels / 2;
        int anchorOffsetY = definition.NavigationSizeInTiles % 2 == 0
            ? 0
            : MapTile.HeightInPixels / 2;
        FixedVector2 dockPosition = FixedVector2.FromPixels(
            checked(anchor.X * MapTile.WidthInPixels +
                footprint.AnchorPixelOffsetX + profile.DockPixelOffset.X - anchorOffsetX),
            checked(anchor.Y * MapTile.HeightInPixels +
                footprint.AnchorPixelOffsetY + profile.DockPixelOffset.Y - anchorOffsetY));
        Rectangle dockFootprint = UnitNavigationGrid.GetFootprintBounds(
            UnitNavigationGrid.GetCell(dockPosition),
            definition.NavigationSizeInTiles);
        if (!UnitNavigationGrid.IsInsideMap(_map, approachFootprint) ||
            !UnitNavigationGrid.IsInsideMap(_map, dockFootprint))
        {
            positions = default;
            return false;
        }

        positions = new DockingPositions(
            UnitNavigationGrid.GetWorldPosition(approachCell),
            dockPosition);
        return true;
    }
}
