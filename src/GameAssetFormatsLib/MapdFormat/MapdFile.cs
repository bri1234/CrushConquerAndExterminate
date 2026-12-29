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

using GameAssetFormatsLib.ContainerFormat;
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MapdFormat;

/// <summary>
/// Represents the palette and tile layers stored in a MAPD file.
/// </summary>
public sealed class MapdFile
{
    private readonly List<MapdLayer> _layers = [];

    /// <summary>
    /// Gets the MAPD layers.
    /// </summary>
    public IReadOnlyList<MapdLayer> Layers => _layers;

    /// <summary>
    /// Gets the MAPD export index, or -1 when the data was read directly.
    /// </summary>
    public int EntryIndex { get; private set; } = -1;

    /// <summary>
    /// Gets the raw first MAPD header value.
    /// </summary>
    /// <remarks>
    /// The executable requires this value to be non-zero, but its exact meaning is unknown.
    /// </remarks>
    public uint HeaderValue
    {
        get; private set;
    }

    /// <summary>
    /// Gets the color palette shared by the layers.
    /// </summary>
    public MapdColorPalette ColorPalette { get; private set; } = new();

    /// <summary>
    /// Reads a MAPD file from raw container entry data.
    /// </summary>
    public void Read(byte[] fileData, int fileOffset)
    {
        ArgumentNullException.ThrowIfNull(fileData);

        _layers.Clear();
        EntryIndex = -1;

        HeaderValue = fileData.ReadUInt32LE(0);
        if (HeaderValue == 0)
        {
            throw new InvalidDataException("The MAPD header value must not be zero.");
        }

        int layerCountValue = (int)fileData.ReadUInt32LE(sizeof(uint));
        if (layerCountValue > 10)
        {
            throw new InvalidDataException($"Invalid MAPD layer count: {layerCountValue}.");
        }

        int layerCount = layerCountValue;
        var layerPointers = new int[layerCount];
        int position = 2 * sizeof(uint);

        for (int index = 0; index < layerCount; index++)
        {
            layerPointers[index] = (int)fileData.ReadUInt32LE(position);
            position += sizeof(uint);
        }

        ColorPalette = new MapdColorPalette();
        ColorPalette.Read(fileData, position);

        foreach (int layerPointer in layerPointers)
        {
            int layerOffset = layerPointer - fileOffset;
            if ((layerOffset < 0) || (layerOffset >= fileData.Length))
            {
                throw new InvalidDataException($"Invalid MAPD layer pointer: {layerPointer}.");
            }

            var layer = new MapdLayer();
            layer.Read(fileData, fileOffset, layerOffset);
            ValidatePixels(layer, ColorPalette);
            _layers.Add(layer);
        }
    }

    /// <summary>Reads only the first layer's terrain, skipping palette, tile images and overlays.</summary>
    public static MapdLayer ReadTerrainLayer(byte[] fileData, int fileOffset)
    {
        ArgumentNullException.ThrowIfNull(fileData);
        if (fileData.Length < 12 || fileData.ReadUInt32LE(0) == 0 || fileData.ReadUInt32LE(4) is < 1 or > 10)
            throw new InvalidDataException("The MAPD entry has no valid terrain layer.");

        long offset = (long)fileData.ReadUInt32LE(8) - fileOffset;
        if (offset < 0 || offset > fileData.Length - 32)
            throw new InvalidDataException("Invalid MAPD terrain layer pointer.");

        var layer = new MapdLayer();
        layer.ReadTerrain(fileData, fileOffset, (int)offset);
        return layer;
    }

    /// <summary>
    /// Renders one MAPD layer as an indexed image.
    /// </summary>
    public Image RenderLayer(int layerIndex, bool transparentPaletteIndexZero = false)
    {
        return _layers[layerIndex].Render(ColorPalette, transparentPaletteIndexZero);
    }

    /// <summary>
    /// Loads MAPD export index 0 from a compressed asset container.
    /// </summary>
    public static MapdFile ReadFromContainer(string fileName)
    {
        return ReadFromContainer(fileName, 0);
    }

    /// <summary>
    /// Loads one MAPD export from a compressed asset container.
    /// </summary>
    public static MapdFile ReadFromContainer(string fileName, int entryIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entryIndex);

        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "MAPD");
        ContainerEntry? entry = entryList?.Entries.FirstOrDefault(item => item.Index == entryIndex);
        if (entry is null)
        {
            throw new InvalidDataException($"No MAPD entry with index {entryIndex} was found in container {fileName}.");
        }

        return ReadContainerEntry(entry);
    }

    /// <summary>
    /// Loads all available MAPD exports from a compressed asset container.
    /// </summary>
    public static IReadOnlyList<MapdFile> ReadAllFromContainer(string fileName)
    {
        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "MAPD");
        if (entryList is null)
        {
            return Array.Empty<MapdFile>();
        }

        var maps = new List<MapdFile>();
        foreach (ContainerEntry entry in entryList.Entries.OrderBy(item => item.Index))
        {
            maps.Add(ReadContainerEntry(entry));
        }

        return maps.AsReadOnly();
    }

    /// <summary>
    /// Parses a MAPD container entry and preserves its export index.
    /// </summary>
    /// <param name="entry">The container entry to parse.</param>
    /// <returns>The parsed MAPD file.</returns>
    private static MapdFile ReadContainerEntry(ContainerEntry entry)
    {
        var map = new MapdFile();

        map.Read(entry.Data, entry.ContainerOffset);
        map.EntryIndex = entry.Index;
        return map;
    }

    /// <summary>
    /// Validates that every layer pixel refers to an available palette entry.
    /// </summary>
    /// <param name="layer">The layer whose tile pixels are validated.</param>
    /// <param name="palette">The palette referenced by the layer.</param>
    private static void ValidatePixels(MapdLayer layer, MapdColorPalette palette)
    {
        foreach (MapdTile tile in layer.TileList.Values)
        {
            foreach (byte pixel in tile.Pixels)
            {
                if (pixel >= palette.ColorsRgb.Length)
                {
                    throw new InvalidDataException($"MAPD pixel refers to missing palette index {pixel}.");
                }
            }
        }
    }
}
