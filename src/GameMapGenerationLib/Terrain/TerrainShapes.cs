/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameMapGenerationLib.Terrain;

/// <summary>
/// Draws basic terrain shapes onto a map from which a multiplayer map is built.
/// </summary>
/// <remarks>
/// The shapes only set terrain attributes. Choosing tile graphics that match them is not part of
/// this class.
/// </remarks>
internal static class TerrainShapes
{
    /// <summary>
    /// Sets one terrain attribute on every tile of an area.
    /// </summary>
    /// <param name="map">The map to draw on.</param>
    /// <param name="area">The tile area, which must lie inside the map.</param>
    /// <param name="terrain">The terrain attribute to set.</param>
    internal static void Fill(GameMap map, Rectangle area, TerrainAttribute terrain)
    {
        ArgumentNullException.ThrowIfNull(map);
        ValidateArea(map, area);
        for (int row = area.Top; row < area.Bottom; row++)
        {
            for (int column = area.Left; column < area.Right; column++)
            {
                map.Tiles[column, row].Terrain = terrain;
            }
        }
    }

    /// <summary>
    /// Divides a whole map into a grid of chambers separated by impassable walls.
    /// </summary>
    /// <param name="map">The map to draw on.</param>
    /// <param name="columns">The number of chamber columns.</param>
    /// <param name="rows">The number of chamber rows.</param>
    /// <param name="wallThickness">The thickness of every wall in tiles.</param>
    /// <param name="gapWidth">
    /// The width of the centered passage between two neighboring chambers, or zero for closed walls.
    /// </param>
    /// <returns>The chamber areas in row-major order.</returns>
    /// <remarks>
    /// The map edge bounds the outer chambers. Tiles left over by dividing the map evenly widen the
    /// first chambers of each row and column.
    /// </remarks>
    internal static IReadOnlyList<Rectangle> AddChamberGrid(
        GameMap map,
        int columns,
        int rows,
        int wallThickness,
        int gapWidth)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(wallThickness);
        ArgumentOutOfRangeException.ThrowIfNegative(gapWidth);
        (int Start, int Length)[] columnSpans = DivideAxis(
            map.WidthInTiles,
            columns,
            wallThickness,
            nameof(columns));
        (int Start, int Length)[] rowSpans = DivideAxis(
            map.HeightInTiles,
            rows,
            wallThickness,
            nameof(rows));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            gapWidth,
            Math.Min(
                columnSpans.Min(span => span.Length),
                rowSpans.Min(span => span.Length)));

        for (int index = 1; index < columnSpans.Length; index++)
        {
            AddWall(
                map,
                columnSpans[index].Start - wallThickness,
                wallThickness,
                vertical: true,
                rowSpans,
                gapWidth);
        }

        for (int index = 1; index < rowSpans.Length; index++)
        {
            AddWall(
                map,
                rowSpans[index].Start - wallThickness,
                wallThickness,
                vertical: false,
                columnSpans,
                gapWidth);
        }

        var rectangles = new Rectangle[checked(rowSpans.Length * columnSpans.Length)];
        int rectangleIndex = 0;
        foreach (var row in rowSpans)
        {
            foreach (var column in columnSpans)
            {
                rectangles[rectangleIndex++] = new Rectangle(column.Start, row.Start, column.Length, row.Length);
            }
        }

        return Array.AsReadOnly(rectangles);
    }

    /// <summary>
    /// Raises an area to a plateau by surrounding it with a band of cliffs that descend outward.
    /// </summary>
    /// <param name="map">The map to draw on.</param>
    /// <param name="area">The plateau including its cliff band, which must lie inside the map.</param>
    /// <param name="cliffThickness">The thickness of the cliff band in tiles.</param>
    /// <remarks>
    /// A cliff attribute names the side on which the terrain is lower, so the band points away from
    /// the plateau on every side and diagonally away at the corners. The tiles inside the band
    /// keep their terrain.
    /// </remarks>
    internal static void AddPlateau(GameMap map, Rectangle area, int cliffThickness)
    {
        ArgumentNullException.ThrowIfNull(map);
        ValidateArea(map, area);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cliffThickness);
        if (area.Width <= 2 * cliffThickness || area.Height <= 2 * cliffThickness)
        {
            throw new ArgumentOutOfRangeException(
                nameof(area),
                $"Area {area} leaves no room inside a {cliffThickness}-tile cliff band.");
        }

        for (int row = area.Top; row < area.Bottom; row++)
        {
            bool north = row < area.Top + cliffThickness;
            bool south = row >= area.Bottom - cliffThickness;
            for (int column = area.Left; column < area.Right; column++)
            {
                bool west = column < area.Left + cliffThickness;
                bool east = column >= area.Right - cliffThickness;
                TerrainAttribute? cliff = (north, south, west, east) switch
                {
                    (true, _, true, _) => TerrainAttribute.CliffNorthWest,
                    (true, _, _, true) => TerrainAttribute.CliffNorthEast,
                    (_, true, true, _) => TerrainAttribute.CliffSouthWest,
                    (_, true, _, true) => TerrainAttribute.CliffSouthEast,
                    (true, _, _, _) => TerrainAttribute.CliffNorth,
                    (_, true, _, _) => TerrainAttribute.CliffSouth,
                    (_, _, true, _) => TerrainAttribute.CliffWest,
                    (_, _, _, true) => TerrainAttribute.CliffEast,
                    _ => null,
                };
                if (cliff is TerrainAttribute terrain)
                {
                    map.Tiles[column, row].Terrain = terrain;
                }
            }
        }
    }

    /// <summary>
    /// Cuts a ramp through the straight cliff band on one side of a plateau.
    /// </summary>
    /// <param name="map">The map to draw on.</param>
    /// <param name="plateau">The plateau area that was passed to <see cref="AddPlateau"/>.</param>
    /// <param name="cliffThickness">The thickness of the plateau's cliff band in tiles.</param>
    /// <param name="side">The side of the plateau the ramp leads down from.</param>
    /// <param name="offset">
    /// The distance in tiles from the corner at the start of that side's straight band.
    /// </param>
    /// <param name="width">The ramp width in tiles.</param>
    /// <remarks>
    /// The ramp attribute names the lower side. Movement does not depend on this convention.
    /// </remarks>
    internal static void AddRamp(
        GameMap map,
        Rectangle plateau,
        int cliffThickness,
        PlateauSide side,
        int offset,
        int width)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cliffThickness);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        int sideLength = side is PlateauSide.North or PlateauSide.South
            ? plateau.Width
            : plateau.Height;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(
            offset + width,
            sideLength - 2 * cliffThickness,
            nameof(width));

        int alongX = plateau.Left + cliffThickness + offset;
        int alongY = plateau.Top + cliffThickness + offset;
        (Rectangle area, TerrainAttribute ramp) = side switch
        {
            PlateauSide.North => (
                new Rectangle(alongX, plateau.Top, width, cliffThickness),
                TerrainAttribute.DownhillNorth),
            PlateauSide.South => (
                new Rectangle(alongX, plateau.Bottom - cliffThickness, width, cliffThickness),
                TerrainAttribute.DownhillSouth),
            PlateauSide.West => (
                new Rectangle(plateau.Left, alongY, cliffThickness, width),
                TerrainAttribute.DownhillWest),
            PlateauSide.East => (
                new Rectangle(plateau.Right - cliffThickness, alongY, cliffThickness, width),
                TerrainAttribute.DownhillEast),
            _ => throw new ArgumentOutOfRangeException(nameof(side)),
        };
        Fill(map, area, ramp);
    }

    /// <summary>
    /// Divides one map axis into chamber spans separated by walls.
    /// </summary>
    /// <param name="mapLength">The map length along the axis in tiles.</param>
    /// <param name="count">The number of chambers along the axis.</param>
    /// <param name="wallThickness">The thickness of every wall in tiles.</param>
    /// <param name="parameterName">The parameter reported when the chambers do not fit.</param>
    /// <returns>The start and length of every chamber span in axis order.</returns>
    private static (int Start, int Length)[] DivideAxis(
        int mapLength,
        int count,
        int wallThickness,
        string parameterName)
    {
        int chamberTiles = mapLength - (count - 1) * wallThickness;
        if (count <= 0 || chamberTiles < count)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                $"{count} chambers with {wallThickness}-tile walls do not fit into " +
                $"{mapLength} tiles.");
        }

        var spans = new (int Start, int Length)[count];
        int start = 0;
        for (int index = 0; index < count; index++)
        {
            int length = chamberTiles / count + (index < chamberTiles % count ? 1 : 0);
            spans[index] = (start, length);
            start += length + wallThickness;
        }

        return spans;
    }

    /// <summary>
    /// Draws one wall across the whole map with a centered passage beside every chamber span.
    /// </summary>
    /// <param name="map">The map to draw on.</param>
    /// <param name="wallStart">The first wall tile across the wall.</param>
    /// <param name="wallThickness">The thickness of the wall in tiles.</param>
    /// <param name="vertical">Whether the wall runs from the top to the bottom edge.</param>
    /// <param name="spans">The chamber spans along the wall.</param>
    /// <param name="gapWidth">The width of every passage in tiles.</param>
    private static void AddWall(
        GameMap map,
        int wallStart,
        int wallThickness,
        bool vertical,
        IReadOnlyList<(int Start, int Length)> spans,
        int gapWidth)
    {
        int segmentStart = 0;
        foreach ((int start, int length) in spans)
        {
            int gapStart = start + (length - gapWidth) / 2;
            AddWallSegment(map, wallStart, wallThickness, vertical, segmentStart, gapStart);
            segmentStart = gapStart + gapWidth;
        }

        int wallLength = vertical ? map.HeightInTiles : map.WidthInTiles;
        AddWallSegment(map, wallStart, wallThickness, vertical, segmentStart, wallLength);
    }

    /// <summary>
    /// Fills one straight piece of a wall with impassable terrain.
    /// </summary>
    /// <param name="map">The map to draw on.</param>
    /// <param name="wallStart">The first wall tile across the wall.</param>
    /// <param name="wallThickness">The thickness of the wall in tiles.</param>
    /// <param name="vertical">Whether the wall runs from the top to the bottom edge.</param>
    /// <param name="from">The first tile of the piece along the wall.</param>
    /// <param name="to">The tile after the piece along the wall.</param>
    private static void AddWallSegment(
        GameMap map,
        int wallStart,
        int wallThickness,
        bool vertical,
        int from,
        int to)
    {
        Rectangle area = vertical
            ? new Rectangle(wallStart, from, wallThickness, to - from)
            : new Rectangle(from, wallStart, to - from, wallThickness);
        Fill(map, area, TerrainAttribute.Impassable);
    }

    /// <summary>
    /// Rejects an area that does not lie completely inside a map.
    /// </summary>
    /// <param name="map">The map the area belongs to.</param>
    /// <param name="area">The tile area to check.</param>
    private static void ValidateArea(GameMap map, Rectangle area)
    {
        if (area.Width < 0 || area.Height < 0 || area.Left < 0 || area.Top < 0 ||
            area.Right > map.WidthInTiles || area.Bottom > map.HeightInTiles)
        {
            throw new ArgumentOutOfRangeException(
                nameof(area),
                $"Area {area} lies outside the {map.WidthInTiles}x{map.HeightInTiles} map.");
        }
    }
}
