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
using GameAssetFormatsLib.MapdFormat;

namespace GameAssetFormatsLib.WaydFormat;

/// <summary>
/// Represents a WAYD waypoint graph and its map-cell assignments.
/// </summary>
public sealed class WaydFile
{
    private const int WaypointHeaderSize = 8;
    private const int EdgeSize = 8;

    private readonly List<WaydWaypoint> _waypoints = [];
    private short[] _cellWaypointIds = [];

    /// <summary>
    /// Initializes an empty WAYD file.
    /// </summary>
    public WaydFile()
    {
        Waypoints = _waypoints.AsReadOnly();
    }

    /// <summary>
    /// Gets the waypoints in identifier order.
    /// </summary>
    public IReadOnlyList<WaydWaypoint> Waypoints
    {
        get;
    }

    /// <summary>
    /// Gets the waypoint identifier assigned to each map cell in row-major order.
    /// A value of -1 denotes an unassigned cell.
    /// </summary>
    public ReadOnlyMemory<short> CellWaypointIds => _cellWaypointIds;

    /// <summary>
    /// Gets the map width in cells.
    /// </summary>
    public int MapWidthInCells
    {
        get; private set;
    }

    /// <summary>
    /// Gets the map height in cells.
    /// </summary>
    public int MapHeightInCells
    {
        get; private set;
    }

    /// <summary>
    /// Gets the WAYD export index, or -1 when the data was read directly.
    /// </summary>
    public int EntryIndex { get; private set; } = -1;

    /// <summary>
    /// Gets the waypoint identifier assigned to a map cell.
    /// </summary>
    public short GetCellWaypointId(int column, int row)
    {
        if ((uint)column >= (uint)MapWidthInCells || (uint)row >= (uint)MapHeightInCells)
        {
            throw new ArgumentOutOfRangeException(nameof(column), "The cell position is outside the map.");
        }

        return _cellWaypointIds[column + row * MapWidthInCells];
    }

    /// <summary>
    /// Reads WAYD data using dimensions supplied by the corresponding MAPD layer.
    /// </summary>
    public void Read(byte[] fileData, int mapWidthInCells, int mapHeightInCells)
    {
        ArgumentNullException.ThrowIfNull(fileData);

        _waypoints.Clear();
        _cellWaypointIds = [];
        MapWidthInCells = 0;
        MapHeightInCells = 0;
        EntryIndex = -1;

        if (mapWidthInCells <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mapWidthInCells), "The map width must be positive.");
        }

        if (mapHeightInCells <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mapHeightInCells), "The map height must be positive.");
        }

        int cellCount = checked(mapWidthInCells * mapHeightInCells);
        int cellDataSize = checked(cellCount * sizeof(short));
        if (fileData.Length < sizeof(int) + cellDataSize)
        {
            throw new InvalidDataException("The WAYD data is too small for the waypoint count and cell assignments.");
        }

        MapWidthInCells = mapWidthInCells;
        MapHeightInCells = mapHeightInCells;

        int latestGraphEndPosition = fileData.Length - cellDataSize;
        int waypointCount = fileData.ReadInt32LE(0);
        if (waypointCount < 0 || waypointCount > (latestGraphEndPosition - sizeof(int)) / WaypointHeaderSize)
        {
            throw new InvalidDataException($"Invalid WAYD waypoint count: {waypointCount}.");
        }

        int position = sizeof(int);
        for (int waypointId = 0; waypointId < waypointCount; waypointId++)
        {
            if (position > latestGraphEndPosition - WaypointHeaderSize)
            {
                throw new InvalidDataException("The WAYD waypoint graph is incomplete.");
            }

            short x = fileData.ReadInt16LE(position);
            short y = fileData.ReadInt16LE(position + sizeof(short));
            int edgeCount = fileData.ReadInt32LE(position + 2 * sizeof(short));
            position += WaypointHeaderSize;

            if (edgeCount < 0 || edgeCount > (latestGraphEndPosition - position) / EdgeSize)
            {
                throw new InvalidDataException($"Invalid WAYD edge count for waypoint {waypointId}: {edgeCount}.");
            }

            var edges = new List<WaydEdge>(edgeCount);
            for (int edgeIndex = 0; edgeIndex < edgeCount; edgeIndex++)
            {
                short targetWaypointId = fileData.ReadInt16LE(position);
                short routeClass = fileData.ReadInt16LE(position + sizeof(short));
                uint routeCost = fileData.ReadUInt32LE(position + 2 * sizeof(short));
                position += EdgeSize;

                if (targetWaypointId < 0 || targetWaypointId >= waypointCount)
                {
                    throw new InvalidDataException($"Invalid WAYD target waypoint identifier: {targetWaypointId}.");
                }

                edges.Add(new WaydEdge(targetWaypointId, routeClass, routeCost));
            }

            _waypoints.Add(new WaydWaypoint(waypointId, x, y, edges));
        }

        if (position > latestGraphEndPosition)
        {
            throw new InvalidDataException("The WAYD waypoint graph overlaps the cell assignments.");
        }

        _cellWaypointIds = new short[cellCount];
        for (int cellIndex = 0; cellIndex < cellCount; cellIndex++)
        {
            short waypointId = fileData.ReadInt16LE(position);
            position += sizeof(short);

            if (waypointId < -1 || waypointId >= waypointCount)
            {
                throw new InvalidDataException($"Invalid WAYD cell waypoint identifier: {waypointId}.");
            }

            _cellWaypointIds[cellIndex] = waypointId;
        }
    }

    /// <summary>
    /// Loads WAYD export index 0 and derives the map dimensions from MAPD export index 0.
    /// </summary>
    public static WaydFile ReadFromContainer(string fileName)
    {
        return ReadFromContainer(fileName, 0);
    }

    /// <summary>
    /// Loads one WAYD export and derives the map dimensions from MAPD export index 0.
    /// </summary>
    public static WaydFile ReadFromContainer(string fileName, int entryIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entryIndex);

        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "WAYD");
        ContainerEntry? entry = entryList?.Entries.FirstOrDefault(item => item.Index == entryIndex);
        if (entry is null)
        {
            throw new InvalidDataException($"No WAYD entry with index {entryIndex} was found in container {fileName}.");
        }

        (int mapWidthInCells, int mapHeightInCells) = ReadMapDimensions(container, fileName);
        return ReadContainerEntry(entry, mapWidthInCells, mapHeightInCells);
    }

    /// <summary>
    /// Loads all available WAYD exports and derives the map dimensions from MAPD export index 0.
    /// </summary>
    public static IReadOnlyList<WaydFile> ReadAllFromContainer(string fileName)
    {
        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "WAYD");
        if (entryList is null)
        {
            return Array.Empty<WaydFile>();
        }

        (int mapWidthInCells, int mapHeightInCells) = ReadMapDimensions(container, fileName);
        var files = new List<WaydFile>();
        foreach (ContainerEntry entry in entryList.Entries.OrderBy(item => item.Index))
        {
            files.Add(ReadContainerEntry(entry, mapWidthInCells, mapHeightInCells));
        }

        return files.AsReadOnly();
    }

    /// <summary>
    /// Parses a WAYD container entry using the corresponding map dimensions.
    /// </summary>
    /// <param name="entry">The container entry to parse.</param>
    /// <param name="mapWidthInCells">The map width in cells.</param>
    /// <param name="mapHeightInCells">The map height in cells.</param>
    /// <returns>The parsed WAYD file.</returns>
    private static WaydFile ReadContainerEntry(ContainerEntry entry, int mapWidthInCells, int mapHeightInCells)
    {
        var file = new WaydFile();

        file.Read(entry.Data, mapWidthInCells, mapHeightInCells);
        file.EntryIndex = entry.Index;
        return file;
    }

    /// <summary>
    /// Reads the main MAPD dimensions required to parse WAYD cell assignments.
    /// </summary>
    /// <param name="container">The parsed asset container.</param>
    /// <param name="fileName">The container file name used in error messages.</param>
    /// <returns>The map width and height in cells.</returns>
    private static (int Width, int Height) ReadMapDimensions(Container container, string fileName)
    {
        ContainerEntryList? mapEntryList = container.EntryLists.FirstOrDefault(item => item.Type == "MAPD");
        ContainerEntry? mapEntry = mapEntryList?.Entries.FirstOrDefault(item => item.Index == 0);
        if (mapEntry is null)
        {
            throw new InvalidDataException($"No MAPD entry with index 0 was found in container {fileName}.");
        }

        var map = new MapdFile();
        map.Read(mapEntry.Data, mapEntry.ContainerOffset);
        if (map.Layers.Count == 0)
        {
            throw new InvalidDataException($"The MAPD entry in container {fileName} contains no layers.");
        }

        MapdLayer layer = map.Layers[0];
        return (layer.MapWidthInTiles, layer.MapHeightInTiles);
    }
}
