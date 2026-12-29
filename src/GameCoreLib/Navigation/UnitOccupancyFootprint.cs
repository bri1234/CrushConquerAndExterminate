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
/// Resolves how much of a map tile one mobile entity occupies.
/// </summary>
internal static class UnitOccupancyFootprint
{
    /// <summary>
    /// Gets the number of sub-cells one unit takes in every tile it covers.
    /// </summary>
    /// <param name="definition">The unit footprint definition.</param>
    /// <returns>One sub-cell, or the complete capacity of a tile.</returns>
    internal static int GetOccupancyWeight(UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.FootprintKind == UnitFootprintKind.SubCell
            ? 1
            : UnitSubCell.SlotCount;
    }

    /// <summary>
    /// Gets the tiles one unit covers at a world position.
    /// </summary>
    /// <param name="definition">The unit footprint definition.</param>
    /// <param name="position">The unit's world position.</param>
    /// <returns>The covered tile bounds.</returns>
    internal static Rectangle GetTileBounds(UnitDefinition definition, FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return UnitNavigationGrid.GetFootprintBounds(
            UnitNavigationGrid.GetCell(position),
            definition.NavigationSizeInTiles);
    }

    /// <summary>
    /// Enumerates the tiles one unit stands on and the sub-cells it takes in each of them.
    /// </summary>
    /// <param name="definition">The unit footprint definition.</param>
    /// <param name="position">The unit's world position.</param>
    /// <returns>Every occupied tile with its occupancy mask.</returns>
    internal static IEnumerable<(Point Cell, int OccupiedMask)> EnumerateTiles(
        UnitDefinition definition,
        FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return EnumerateTiles(
            definition,
            UnitNavigationGrid.GetCell(position),
            UnitSubCell.GetSlot(position));
    }

    /// <summary>
    /// Enumerates the tiles one unit stands on and the sub-cells it takes in each of them.
    /// </summary>
    /// <param name="definition">The unit footprint definition.</param>
    /// <param name="anchor">The prospective anchor cell.</param>
    /// <param name="slot">The sub-cell slot, which whole-tile units ignore.</param>
    /// <returns>Every occupied tile with its occupancy mask.</returns>
    internal static IEnumerable<(Point Cell, int OccupiedMask)> EnumerateTiles(
        UnitDefinition definition,
        Point anchor,
        int slot)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (definition.FootprintKind == UnitFootprintKind.SubCell)
        {
            return [(anchor, UnitSubCell.GetMaskBit(slot))];
        }

        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        return EnumerateCompleteTiles(footprint);
    }

    /// <summary>
    /// Enumerates every tile of a footprint as a completely occupied tile.
    /// </summary>
    /// <param name="footprint">The occupied tile bounds.</param>
    /// <returns>Every tile of the footprint with a full occupancy mask.</returns>
    private static IEnumerable<(Point Cell, int OccupiedMask)> EnumerateCompleteTiles(
        Rectangle footprint)
    {
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                yield return (new Point(column, row), UnitSubCell.FullMask);
            }
        }
    }

}
