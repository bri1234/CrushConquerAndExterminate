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

using GameCoreLib.Map;

namespace GameCoreLib.Buildings;

/// <summary>
/// Describes the complete rectangular tile area reserved by one building.
/// </summary>
public sealed class BuildingFootprint
{
    /// <summary>Gets the horizontal tile offset from the entity anchor to the left edge.</summary>
    public int XOffsetInTiles
    {
        get;
    }

    /// <summary>Gets the vertical tile offset from the entity anchor to the top edge.</summary>
    public int YOffsetInTiles
    {
        get;
    }

    /// <summary>Gets the width of the reserved rectangle in tiles.</summary>
    public int WidthInTiles
    {
        get;
    }

    /// <summary>Gets the height of the reserved rectangle in tiles.</summary>
    public int HeightInTiles
    {
        get;
    }

    /// <summary>Gets the number of tiles in the complete reserved rectangle.</summary>
    public int TileCount => checked(WidthInTiles * HeightInTiles);

    /// <summary>Gets the MSB-first per-cell occupancy mask.</summary>
    public uint OccupancyMask
    {
        get;
    }

    /// <summary>
    /// Gets the smallest rectangle around the cells the building really stands on, relative to
    /// the reserved rectangle.
    /// </summary>
    /// <remarks>
    /// The reserved rectangle reaches as far up as the sprite is tall, while the mask marks
    /// only the ground the building rests on. Anything that asks where the building physically
    /// is wants this instead of the whole rectangle.
    /// </remarks>
    public Rectangle OccupiedBounds
    {
        get;
    }

    /// <summary>
    /// Gets the horizontal pixel offset from the anchor tile corner to the building position.
    /// </summary>
    public int AnchorPixelOffsetX =>
        WidthInTiles % 2 == 0 ? 0 : MapTile.WidthInPixels / 2;

    /// <summary>
    /// Gets the vertical pixel offset from the anchor tile corner to the building position.
    /// </summary>
    public int AnchorPixelOffsetY =>
        HeightInTiles % 2 == 0 ? 0 : MapTile.HeightInPixels / 2;

    /// <summary>Creates a validated building footprint.</summary>
    /// <param name="xOffsetInTiles">The horizontal offset from the entity anchor.</param>
    /// <param name="yOffsetInTiles">The vertical offset from the entity anchor.</param>
    /// <param name="widthInTiles">The positive rectangle width.</param>
    /// <param name="heightInTiles">The positive rectangle height.</param>
    /// <param name="occupancyMask">The MSB-first occupancy mask.</param>
    internal BuildingFootprint(
        int xOffsetInTiles,
        int yOffsetInTiles,
        int widthInTiles,
        int heightInTiles,
        uint occupancyMask)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(widthInTiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(heightInTiles);
        if (checked(widthInTiles * heightInTiles) > 32)
        {
            throw new ArgumentOutOfRangeException(
                nameof(widthInTiles),
                "A footprint cannot exceed the 32 cells represented by its occupancy mask.");
        }

        XOffsetInTiles = xOffsetInTiles;
        YOffsetInTiles = yOffsetInTiles;
        WidthInTiles = widthInTiles;
        HeightInTiles = heightInTiles;
        OccupancyMask = occupancyMask;
        OccupiedBounds = CreateOccupiedBounds(widthInTiles, heightInTiles, occupancyMask);
    }

    /// <summary>
    /// Measures the smallest rectangle that holds every occupied cell of one mask.
    /// </summary>
    /// <param name="widthInTiles">The rectangle width.</param>
    /// <param name="heightInTiles">The rectangle height.</param>
    /// <param name="occupancyMask">The MSB-first occupancy mask.</param>
    /// <returns>
    /// The measured rectangle, or the complete reserved rectangle for an empty mask.
    /// </returns>
    /// <remarks>
    /// Two of the occupancy masks are not rectangles: they leave the two upper corners free.
    /// Rounding those up to the enclosing rectangle keeps this one rectangle instead of a set
    /// of cells, at the price of two corner tiles on two buildings.
    /// </remarks>
    private static Rectangle CreateOccupiedBounds(
        int widthInTiles,
        int heightInTiles,
        uint occupancyMask)
    {
        int left = widthInTiles;
        int top = heightInTiles;
        int right = -1;
        int bottom = -1;
        for (int row = 0; row < heightInTiles; row++)
        {
            for (int column = 0; column < widthInTiles; column++)
            {
                if ((occupancyMask & (0x80000000U >> (row * widthInTiles + column))) == 0)
                {
                    continue;
                }

                left = Math.Min(left, column);
                top = Math.Min(top, row);
                right = Math.Max(right, column);
                bottom = Math.Max(bottom, row);
            }
        }

        return right < 0
            ? new Rectangle(0, 0, widthInTiles, heightInTiles)
            : new Rectangle(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>
    /// Resolves the reserved rectangle from an entity anchor tile.
    /// </summary>
    /// <param name="anchorColumn">The entity anchor tile column.</param>
    /// <param name="anchorRow">The entity anchor tile row.</param>
    /// <returns>The complete reserved rectangle in tile coordinates.</returns>
    public Rectangle GetTileBounds(int anchorColumn, int anchorRow) =>
        new(
            checked(anchorColumn + XOffsetInTiles),
            checked(anchorRow + YOffsetInTiles),
            WidthInTiles,
            HeightInTiles);

    /// <summary>
    /// Resolves the rectangle around the cells the building stands on from an anchor tile.
    /// </summary>
    /// <param name="anchorColumn">The entity anchor tile column.</param>
    /// <param name="anchorRow">The entity anchor tile row.</param>
    /// <returns>The occupied rectangle in tile coordinates.</returns>
    public Rectangle GetOccupiedTileBounds(int anchorColumn, int anchorRow) =>
        new(
            checked(anchorColumn + XOffsetInTiles + OccupiedBounds.X),
            checked(anchorRow + YOffsetInTiles + OccupiedBounds.Y),
            OccupiedBounds.Width,
            OccupiedBounds.Height);

    /// <summary>
    /// Resolves the footprint-aligned world position for one tile-grid anchor.
    /// </summary>
    /// <param name="anchorColumn">The entity anchor tile column.</param>
    /// <param name="anchorRow">The entity anchor tile row.</param>
    /// <returns>The building position aligned by the footprint parity.</returns>
    public FixedVector2 GetAnchorPosition(int anchorColumn, int anchorRow) =>
        FixedVector2.FromPixels(
            checked(anchorColumn * MapTile.WidthInPixels + AnchorPixelOffsetX),
            checked(anchorRow * MapTile.HeightInPixels + AnchorPixelOffsetY));

    /// <summary>Determines whether one relative footprint cell uses the building-occupancy flags.</summary>
    /// <param name="relativeColumn">The zero-based column inside the footprint.</param>
    /// <param name="relativeRow">The zero-based row inside the footprint.</param>
    /// <returns>Whether the corresponding MSB-first occupancy-mask bit is set.</returns>
    public bool IsOccupiedCell(int relativeColumn, int relativeRow)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(relativeColumn, WidthInTiles);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(relativeRow, HeightInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(relativeColumn);
        ArgumentOutOfRangeException.ThrowIfNegative(relativeRow);
        int index = checked(relativeRow * WidthInTiles + relativeColumn);
        return (OccupancyMask & (0x80000000U >> index)) != 0;
    }
}
