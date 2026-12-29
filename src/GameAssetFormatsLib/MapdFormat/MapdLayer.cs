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

using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MapdFormat;

/// <summary>
/// Represents one tile layer in a MAPD file.
/// </summary>
public sealed class MapdLayer
{
    private const uint LayerMagic = 0x5343524C;
    private const uint TilePointerFlagsMask = 0x00000003;

    private readonly List<MapdTileReference> _tileReferences = [];

    /// <summary>
    /// Gets the tile width in pixels.
    /// </summary>
    public int TileWidthInPixels
    {
        get; private set;
    }

    /// <summary>
    /// Gets the tile height in pixels.
    /// </summary>
    public int TileHeightInPixels
    {
        get; private set;
    }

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
    /// Gets the map width in pixels.
    /// </summary>
    public int MapWidthInPixels
    {
        get; private set;
    }

    /// <summary>
    /// Gets the map height in pixels.
    /// </summary>
    public int MapHeightInPixels
    {
        get; private set;
    }

    /// <summary>
    /// Gets the tile offset used at every map position.
    /// </summary>
    public List<int> TileMap { get; } = [];

    /// <summary>
    /// Gets the raw tile pointers, their container offsets, and their pointer flags.
    /// </summary>
    public IReadOnlyList<MapdTileReference> TileReferences => _tileReferences;

    /// <summary>
    /// Gets the unique tiles indexed by their container offset.
    /// </summary>
    public Dictionary<int, MapdTile> TileList { get; } = [];

    /// <summary>
    /// Gets the terrain attributes of this layer.
    /// </summary>
    public MapdTerrainAttributes TerrainAttributes { get; } = new();

    /// <summary>
    /// Gets the tile at a map position.
    /// </summary>
    public MapdTile GetTile(int tileColumn, int tileRow)
    {
        if ((tileColumn >= MapWidthInTiles) || (tileRow >= MapHeightInTiles))
        {
            throw new ArgumentOutOfRangeException(nameof(tileColumn), "The tile position is outside the layer.");
        }

        int tileId = TileMap[tileColumn + tileRow * MapWidthInTiles];
        return TileList[tileId];
    }

    /// <summary>
    /// Reads a MAPD layer.
    /// </summary>
    public void Read(byte[] fileData, int fileOffset, int layerOffset)
    {
        ArgumentNullException.ThrowIfNull(fileData);

        ReadTerrain(fileData, fileOffset, layerOffset);
        ReadTiles(fileData, fileOffset, layerOffset + 32);
    }

    /// <summary>Reads dimensions and movement attributes without decoding any graphics.</summary>
    internal void ReadTerrain(byte[] fileData, int fileOffset, int layerOffset)
    {
        ReadHeader(fileData, layerOffset);

        int terrainPointer = (int)fileData.ReadUInt32LE(layerOffset + 28);
        int terrainOffset = GetRelativeOffset(terrainPointer, fileOffset, fileData.Length);
        TerrainAttributes.Read(fileData, terrainOffset, MapWidthInTiles, MapHeightInTiles);
    }

    /// <summary>
    /// Renders the complete layer as an indexed image.
    /// </summary>
    public Image Render(MapdColorPalette colorPalette, bool transparentPaletteIndexZero = false)
    {
        ArgumentNullException.ThrowIfNull(colorPalette);

        var image = new Image(MapWidthInPixels, MapHeightInPixels);
        colorPalette.ApplyTo(image, transparentPaletteIndexZero);

        for (int tileRow = 0; tileRow < MapHeightInTiles; tileRow++)
        {
            for (int tileColumn = 0; tileColumn < MapWidthInTiles; tileColumn++)
            {
                MapdTile tile = GetTile(tileColumn, tileRow);
                int targetX = tileColumn * TileWidthInPixels;
                int targetY = tileRow * TileHeightInPixels;

                for (int pixelRow = 0; pixelRow < TileHeightInPixels; pixelRow++)
                {
                    int sourceOffset = pixelRow * TileWidthInPixels;
                    int targetOffset = targetX + (targetY + pixelRow) * MapWidthInPixels;
                    Array.Copy(tile.Pixels, sourceOffset, image.PixelIndices, targetOffset, TileWidthInPixels);
                }
            }
        }

        return image;
    }

    /// <summary>
    /// Reads and validates the dimensions stored in the MAPD layer header.
    /// </summary>
    /// <param name="fileData">The raw MAPD file data.</param>
    /// <param name="layerOffset">The offset at which the layer header begins.</param>
    /// <exception cref="InvalidDataException">
    /// The layer magic is missing or the stored dimensions are invalid or inconsistent.
    /// </exception>
    private void ReadHeader(byte[] fileData, int layerOffset)
    {
        if (fileData.ReadUInt32LE(layerOffset) != LayerMagic)
        {
            throw new InvalidDataException("The MAPD layer does not start with SCRL.");
        }

        TileWidthInPixels = ReadDimension(fileData, layerOffset + 4, "tile width");
        TileHeightInPixels = ReadDimension(fileData, layerOffset + 8, "tile height");
        MapWidthInTiles = ReadDimension(fileData, layerOffset + 12, "map width in tiles");
        MapHeightInTiles = ReadDimension(fileData, layerOffset + 16, "map height in tiles");
        MapWidthInPixels = ReadDimension(fileData, layerOffset + 20, "map width in pixels");
        MapHeightInPixels = ReadDimension(fileData, layerOffset + 24, "map height in pixels");

        if (TileWidthInPixels * MapWidthInTiles != MapWidthInPixels)
        {
            throw new InvalidDataException("The MAPD layer width is inconsistent.");
        }

        if (TileHeightInPixels * MapHeightInTiles != MapHeightInPixels)
        {
            throw new InvalidDataException("The MAPD layer height is inconsistent.");
        }
    }

    /// <summary>
    /// Reads the tile map and every unique tile referenced by the layer.
    /// </summary>
    /// <param name="fileData">The raw MAPD file data.</param>
    /// <param name="fileOffset">The offset of the MAPD file within its container.</param>
    /// <param name="tilesOffset">The offset at which the tile map begins.</param>
    private void ReadTiles(byte[] fileData, int fileOffset, int tilesOffset)
    {
        int tileCount = MapWidthInTiles * MapHeightInTiles;
        TileMap.Clear();
        _tileReferences.Clear();
        TileList.Clear();
        TileList[0] = new MapdTile(TileWidthInPixels, TileHeightInPixels);

        int position = tilesOffset;
        for (int index = 0; index < tileCount; index++)
        {
            uint rawPointer = fileData.ReadUInt32LE(position);
            int tileOffset = (int)(rawPointer & ~TilePointerFlagsMask);
            position += 4;
            TileMap.Add(tileOffset);
            _tileReferences.Add(new MapdTileReference(rawPointer, tileOffset));

            if (tileOffset == 0 || TileList.ContainsKey(tileOffset))
            {
                continue;
            }

            int relativeOffset = GetRelativeOffset(tileOffset, fileOffset, fileData.Length);
            var tile = new MapdTile();
            tile.Read(fileData, relativeOffset, TileWidthInPixels, TileHeightInPixels);
            TileList[tileOffset] = tile;
        }
    }

    /// <summary>
    /// Reads a positive layer dimension from the specified data position.
    /// </summary>
    /// <param name="data">The raw MAPD file data.</param>
    /// <param name="position">The position of the dimension value.</param>
    /// <param name="name">The dimension name used in error messages.</param>
    /// <returns>The validated dimension.</returns>
    /// <exception cref="InvalidDataException">
    /// The dimension is zero or exceeds the supported range.
    /// </exception>
    private static int ReadDimension(byte[] data, int position, string name)
    {
        uint value = data.ReadUInt32LE(position);
        if (value == 0 || value > int.MaxValue)
        {
            throw new InvalidDataException($"Invalid MAPD {name}: {value}.");
        }

        return (int)value;
    }

    /// <summary>
    /// Converts an absolute container pointer to an offset relative to the MAPD file.
    /// </summary>
    /// <param name="pointer">The absolute pointer stored in the MAPD data.</param>
    /// <param name="fileOffset">The offset of the MAPD file within its container.</param>
    /// <param name="dataLength">The length of the MAPD file data.</param>
    /// <returns>The validated offset relative to the MAPD file.</returns>
    /// <exception cref="InvalidDataException">
    /// The resulting offset is outside the MAPD file data.
    /// </exception>
    private static int GetRelativeOffset(int pointer, int fileOffset, int dataLength)
    {
        int offset = pointer - fileOffset;
        if (offset < 0 || offset >= dataLength)
        {
            throw new InvalidDataException($"Invalid MAPD pointer: {pointer}.");
        }

        return offset;
    }
}
