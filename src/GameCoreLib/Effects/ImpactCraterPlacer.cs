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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Effects;

/// <summary>Leaves impact craters on the tiles around a destroyed building.</summary>
internal sealed class ImpactCraterPlacer
{
    /// <summary>The sprite whose thirteen sequences show the crater stages.</summary>
    internal const int CraterSpriteId = 0;

    /// <summary>The number of crater stages, one sequence of sprite 0 each.</summary>
    internal const int StageCount = 13;

    /// <summary>Default limit on persistent craters.</summary>
    internal const int MaximumCraterCount = 40;

    /// <summary>The exclusive bound of the 16-bit random value.</summary>
    private const int RandomValueBound = 0x10000;

    /// <summary>The exclusive bound of the halved random value that places a crater.</summary>
    private const int CraterChanceBound = 0x2FFF;

    /// <summary>The mask selecting the starting stage from the halved random value.</summary>
    private const int StartingStageMask = 7;

    /// <summary>Width of the impassable map border.</summary>
    private const int MapBorderInTiles = 2;

    private readonly GameMap _map;

    /// <summary>Creates a crater placer for one map.</summary>
    /// <param name="map">The map receiving the craters.</param>
    internal ImpactCraterPlacer(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Places or deepens the craters around one destroyed building.
    /// </summary>
    /// <param name="structure">The destroyed building, which still occupies its tiles.</param>
    internal void PlaceAround(StructureEntity structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        int column = GetTileCoordinate(structure.Position.X);
        int row = GetTileCoordinate(structure.Position.Y);

        // Visit columns in a stable order to preserve the random sequence.
        bool[,]? substance = null;
        for (int x = column - 1; x <= column + 1; x++)
        {
            for (int y = row; y <= row + 1; y++)
            {
                if (x < 0 || y < 0 || x >= _map.WidthInTiles || y >= _map.HeightInTiles)
                {
                    continue;
                }

                int halvedValue = structure.NextRandomBelow(RandomValueBound) >> 1;
                if (halvedValue >= CraterChanceBound)
                {
                    continue;
                }

                substance ??= CreateSubstanceMap();
                var tile = new Point(x, y);
                if (!CanHoldCrater(tile, substance))
                {
                    continue;
                }

                PlaceCrater(structure, tile, halvedValue & StartingStageMask);
            }
        }
    }

    /// <summary>
    /// Advances an existing crater on a tile or creates a new one there.
    /// </summary>
    /// <param name="structure">The destroyed building that supplies the identifier.</param>
    /// <param name="tile">The tile receiving the crater.</param>
    /// <param name="startingStage">The stage a new crater starts at.</param>
    private void PlaceCrater(StructureEntity structure, Point tile, int startingStage)
    {
        FixedVector2 position = FixedVector2.FromPixels(
            tile.X * MapTile.WidthInPixels,
            tile.Y * MapTile.HeightInPixels);
        GroundDecalEntity[] craters = _map.Entities
            .OfType<GroundDecalEntity>()
            .Where(decal => decal.CraterSequence is not null)
            .ToArray();
        GroundDecalEntity? existing = craters.FirstOrDefault(crater => crater.Position == position);
        if (existing is not null)
        {
            existing.AnimationIndex = (existing.AnimationIndex + 1) % StageCount;
            return;
        }

        int sequence = 0;
        if (craters.Length > 0)
        {
            sequence = craters.Max(crater => crater.CraterSequence!.Value) + 1;
        }

        if (craters.Length >= MaximumCraterCount)
        {
            _map.RemoveEntity(craters.MinBy(crater => crater.CraterSequence!.Value)!);
        }

        var crater = new GroundDecalEntity(
            position,
            ownerId: 0,
            CraterSpriteId,
            startingStage,
            sequence);
        crater.RestorePersistentState(DeterministicEntityId.Derive(
            structure.Id,
            (ulong)((tile.Y * _map.WidthInTiles) + tile.X),
            DeterministicEntityId.ImpactCraterSalt));
        _map.AddEntity(crater);
    }

    /// <summary>Checks whether the tile can hold a crater.</summary>
    /// <param name="tile">The tile inside the map.</param>
    /// <param name="substance">The building substance of every tile.</param>
    /// <returns>Whether the tile may hold a crater.</returns>
    private bool CanHoldCrater(Point tile, bool[,] substance)
    {
        if (IsOilSource(tile))
        {
            return true;
        }

        return !IsStaticallyImpassable(tile) && !substance[tile.X, tile.Y];
    }

    /// <summary>Gets whether a tile carries the static impassable flag.</summary>
    /// <param name="tile">The tile inside the map.</param>
    /// <returns>Whether the tile is statically impassable.</returns>
    private bool IsStaticallyImpassable(Point tile)
    {
        if (tile.X < MapBorderInTiles ||
            tile.Y < MapBorderInTiles ||
            tile.X >= _map.WidthInTiles - MapBorderInTiles ||
            tile.Y >= _map.HeightInTiles - MapBorderInTiles)
        {
            return true;
        }

        return _map.Tiles[tile.X, tile.Y].Terrain is TerrainAttribute.NoGo or
            TerrainAttribute.Impassable or
            >= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast;
    }

    /// <summary>Gets whether an oil source lies on a tile.</summary>
    /// <param name="tile">The tile inside the map.</param>
    /// <returns>Whether the tile holds an oil source.</returns>
    private bool IsOilSource(Point tile) =>
        _map.Entities.OfType<OilPatch>().Any(oilPatch =>
            GetTileCoordinate(oilPatch.Position.X) == tile.X &&
            GetTileCoordinate(oilPatch.Position.Y) == tile.Y);

    /// <summary>Marks every tile a building or tower stands on.</summary>
    /// <returns>The building substance of every map tile.</returns>
    private bool[,] CreateSubstanceMap()
    {
        var substance = new bool[_map.WidthInTiles, _map.HeightInTiles];
        foreach (StructureEntity structure in _map.Entities.OfType<StructureEntity>())
        {
            if (structure is Fence ||
                !BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition))
            {
                continue;
            }

            BuildingFootprint footprint = definition.Footprint;
            Rectangle bounds = footprint.GetTileBounds(
                GetTileCoordinate(structure.Position.X),
                GetTileCoordinate(structure.Position.Y));
            for (int row = 0; row < bounds.Height; row++)
            {
                for (int column = 0; column < bounds.Width; column++)
                {
                    int x = bounds.Left + column;
                    int y = bounds.Top + row;
                    if (x >= 0 && y >= 0 && x < _map.WidthInTiles && y < _map.HeightInTiles &&
                        footprint.IsOccupiedCell(column, row))
                    {
                        substance[x, y] = true;
                    }
                }
            }
        }

        return substance;
    }

    /// <summary>
    /// Converts a non-negative world coordinate to the tile containing it.
    /// </summary>
    /// <param name="coordinate">The world coordinate.</param>
    /// <returns>Tile coordinate.</returns>
    private static int GetTileCoordinate(Fixed64 coordinate) =>
        checked((int)(coordinate.RawValue / ((long)MapTile.WidthInPixels * Fixed64.OneRaw)));
}
