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

namespace GameAssetFormatsLib.MapdFormat;

/// <summary>
/// Stores the terrain attribute of every tile in a MAPD layer.
/// </summary>
public sealed class MapdTerrainAttributes
{
    private TerrainAttribute[] _terrainAttributes = [];

    /// <summary>
    /// Gets the map width in tiles.
    /// </summary>
    public int MapWidthInTiles
    {
        get; private set;
    }

    /// <summary>
    /// Gets the map height in tiles.
    /// </summary>
    public int MapHeightInTiles
    {
        get; private set;
    }

    /// <summary>
    /// Gets the terrain attributes stored row by row.
    /// </summary>
    public ReadOnlyMemory<TerrainAttribute> TerrainAttributes => _terrainAttributes;

    /// <summary>
    /// Gets a terrain attribute.
    /// </summary>
    public TerrainAttribute GetTerrainAttribute(int column, int row)
    {
        if ((column >= MapWidthInTiles) || (row >= MapHeightInTiles))
        {
            throw new ArgumentOutOfRangeException(nameof(column), "The tile position is outside the map.");
        }

        return _terrainAttributes[column + row * MapWidthInTiles];
    }

    /// <summary>
    /// Reads terrain attributes from MAPD data.
    /// </summary>
    public void Read(byte[] fileData, int offset, int mapWidthInTiles, int mapHeightInTiles)
    {
        ArgumentNullException.ThrowIfNull(fileData);

        int count = checked(mapWidthInTiles * mapHeightInTiles);
        if ((mapWidthInTiles <= 0) || (mapHeightInTiles <= 0) || (offset < 0) || (offset > fileData.Length - count))
        {
            throw new InvalidDataException("The MAPD terrain attributes have an invalid data range.");
        }

        MapWidthInTiles = mapWidthInTiles;
        MapHeightInTiles = mapHeightInTiles;
        _terrainAttributes = new TerrainAttribute[count];

        for (int index = 0; index < count; index++)
        {
            byte value = fileData[offset + index];
            if (value > (byte)TerrainAttribute.Underground)
            {
                throw new InvalidDataException($"Invalid MAPD terrain attribute: {value}.");
            }

            _terrainAttributes[index] = (TerrainAttribute)value;
        }
    }
}
