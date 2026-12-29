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
using GameAssetFormatsLib.MapdFormat;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Render;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Helper;

/// <summary>
/// Imports original game assets into the shared runtime model.
/// </summary>
public static class ImportHelper
{
    private const int MainMapEntryIndex = 0;
    private const int TerrainLayerIndex = 0;
    private const int OverlayLayerIndex = 1;

    /// <summary>
    /// Imports the supported data from a KKND map container.
    /// </summary>
    /// <remarks>
    /// The main MAPD entry supplies terrain, overlay graphics, and terrain
    /// attributes. The main CPLC entry supplies multiplayer start positions,
    /// structures, oil sources, and technology bunkers. CPLC does not store
    /// runtime structure damage, so regular imported structures start operational
    /// with their definition's full hit points. Other container data is currently ignored because it has
    /// no equivalent in the shared map model.
    /// </remarks>
    public static RenderableLevel ImportKkndLevel(
        GraphicsDevice graphicsDevice,
        string containerFilePath)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ImportedGameLevelData importedLevel = ImportKkndLevelData(containerFilePath);

        Texture2D tileset = ImportedTilesetFactory.CreateTexture(graphicsDevice, importedLevel);

        try
        {
            return new RenderableLevel(importedLevel.Level, tileset, ownsTileset: true);
        }
        catch
        {
            tileset.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Imports the supported data from a KKND map container without creating GPU resources.
    /// </summary>
    /// <param name="containerFilePath">The path of the original LPM or LPS container.</param>
    /// <returns>The imported level and its CPU-side RGBA tileset.</returns>
    public static ImportedGameLevelData ImportKkndLevelData(string containerFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerFilePath);

        var container = new Container();
        container.ReadContainerFile(containerFilePath);

        ContainerEntry mapEntry = FindEntry(container, "MAPD", MainMapEntryIndex)
            ?? throw new InvalidDataException(
                $"The container does not contain MAPD entry {MainMapEntryIndex}.");

        var mapdFile = new MapdFile();
        mapdFile.Read(mapEntry.Data, mapEntry.ContainerOffset);

        if (mapdFile.Layers.Count == 0)
        {
            throw new InvalidDataException("The main MAPD entry contains no layers.");
        }

        MapdLayer terrainLayer = mapdFile.Layers[TerrainLayerIndex];
        ValidateTerrainLayer(terrainLayer);

        MapdLayer? overlayLayer = mapdFile.Layers.Count > OverlayLayerIndex
            ? mapdFile.Layers[OverlayLayerIndex]
            : null;

        if (overlayLayer is not null)
        {
            ValidateOverlayLayer(terrainLayer, overlayLayer);
        }

        var atlasTiles = new List<(MapdTile Tile, bool TransparentPaletteIndexZero)>();
        Dictionary<int, int> terrainTileIds = AddAtlasTiles(
            terrainLayer,
            transparentPaletteIndexZero: false,
            atlasTiles);
        Dictionary<int, int>? overlayTileIds = overlayLayer is null
            ? null
            : AddAtlasTiles(
                overlayLayer,
                transparentPaletteIndexZero: true,
                atlasTiles);

        GameMap gameMap = CreateGameMap(
            terrainLayer,
            overlayLayer,
            terrainTileIds,
            overlayTileIds);
        var gameLevel = new GameLevel(gameMap);
        KkndEntityImporter.Import(
            container,
            gameLevel,
            Path.GetFileNameWithoutExtension(containerFilePath));

        return ImportedTilesetFactory.CreateData(
            gameLevel,
            mapdFile.ColorPalette,
            atlasTiles);
    }

    /// <summary>Reads playable terrain and neutral objectives without importing any source graphics.</summary>
    public static GameLevel ImportKkndLayout(string containerFilePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerFilePath);
        var container = new Container();
        container.ReadContainerFile(containerFilePath);
        ContainerEntry entry = FindEntry(container, "MAPD", MainMapEntryIndex)
            ?? throw new InvalidDataException("Missing MAPD terrain.");
        MapdLayer layer = MapdFile.ReadTerrainLayer(entry.Data, entry.ContainerOffset);
        ValidateTerrainLayer(layer);

        var map = new GameMap(layer.MapWidthInTiles, layer.MapHeightInTiles);
        for (int y = 0; y < map.HeightInTiles; y++)
        for (int x = 0; x < map.WidthInTiles; x++)
            map.Tiles[x, y].Terrain = layer.TerrainAttributes.GetTerrainAttribute(x, y).ToShared();

        var level = new GameLevel(map);
        KkndEntityImporter.Import(container, level, Path.GetFileNameWithoutExtension(containerFilePath), layoutOnly: true);
        return level;
    }

    /// <summary>
    /// Finds a container entry by its four-character type and export index.
    /// </summary>
    /// <param name="container">The parsed asset container.</param>
    /// <param name="type">The four-character entry type.</param>
    /// <param name="index">The export index within the entry list.</param>
    /// <returns>The matching entry, or <see langword="null"/> when it does not exist.</returns>
    private static ContainerEntry? FindEntry(Container container, string type, int index)
    {
        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(entry => entry.Type == type);
        return entryList?.Entries.FirstOrDefault(entry => entry.Index == index);
    }

    /// <summary>
    /// Validates that the terrain layer uses the tile size supported by the runtime map.
    /// </summary>
    /// <param name="layer">The terrain layer to validate.</param>
    private static void ValidateTerrainLayer(MapdLayer layer)
    {
        if (layer.TileWidthInPixels != MapTile.WidthInPixels ||
            layer.TileHeightInPixels != MapTile.HeightInPixels)
        {
            throw new InvalidDataException(
                $"The terrain layer uses {layer.TileWidthInPixels}x{layer.TileHeightInPixels} pixel tiles; " +
                $"{MapTile.WidthInPixels}x{MapTile.HeightInPixels} pixels are required.");
        }
    }

    /// <summary>
    /// Validates that the overlay layer matches the runtime tile size and terrain dimensions.
    /// </summary>
    /// <param name="terrainLayer">The terrain layer used as the dimension reference.</param>
    /// <param name="overlayLayer">The overlay layer to validate.</param>
    private static void ValidateOverlayLayer(MapdLayer terrainLayer, MapdLayer overlayLayer)
    {
        if (overlayLayer.TileWidthInPixels != MapTile.WidthInPixels ||
            overlayLayer.TileHeightInPixels != MapTile.HeightInPixels)
        {
            throw new InvalidDataException(
                $"The overlay layer uses {overlayLayer.TileWidthInPixels}x{overlayLayer.TileHeightInPixels} pixel tiles; " +
                $"{MapTile.WidthInPixels}x{MapTile.HeightInPixels} pixels are required.");
        }

        if (overlayLayer.MapWidthInTiles != terrainLayer.MapWidthInTiles ||
            overlayLayer.MapHeightInTiles != terrainLayer.MapHeightInTiles)
        {
            throw new InvalidDataException("The terrain and overlay layers have different map dimensions.");
        }
    }

    /// <summary>
    /// Adds the unique tiles referenced by one MAPD layer to the runtime atlas.
    /// </summary>
    /// <param name="layer">The source MAPD layer.</param>
    /// <param name="transparentPaletteIndexZero">
    /// Whether palette index zero must be transparent for tiles from this layer.
    /// </param>
    /// <param name="atlasTiles">The target list of atlas tile definitions.</param>
    /// <returns>A mapping from MAPD tile offsets to runtime atlas identifiers.</returns>
    private static Dictionary<int, int> AddAtlasTiles(
        MapdLayer layer,
        bool transparentPaletteIndexZero,
        List<(MapdTile Tile, bool TransparentPaletteIndexZero)> atlasTiles)
    {
        var tileIds = new Dictionary<int, int>();

        foreach (int tileOffset in layer.TileMap)
        {
            if ((transparentPaletteIndexZero && tileOffset == 0) || tileIds.ContainsKey(tileOffset))
            {
                continue;
            }

            tileIds.Add(tileOffset, atlasTiles.Count);
            atlasTiles.Add((layer.TileList[tileOffset], transparentPaletteIndexZero));
        }

        return tileIds;
    }

    /// <summary>
    /// Converts MAPD terrain and overlay cells into the shared map model.
    /// </summary>
    /// <param name="terrainLayer">The source terrain layer.</param>
    /// <param name="overlayLayer">The optional source overlay layer.</param>
    /// <param name="terrainTileIds">The terrain tile offset-to-atlas mapping.</param>
    /// <param name="overlayTileIds">The optional overlay tile offset-to-atlas mapping.</param>
    /// <returns>The converted game map.</returns>
    private static GameMap CreateGameMap(
        MapdLayer terrainLayer,
        MapdLayer? overlayLayer,
        IReadOnlyDictionary<int, int> terrainTileIds,
        IReadOnlyDictionary<int, int>? overlayTileIds)
    {
        var gameMap = new GameMap(terrainLayer.MapWidthInTiles, terrainLayer.MapHeightInTiles);

        for (int row = 0; row < gameMap.HeightInTiles; row++)
        {
            for (int column = 0; column < gameMap.WidthInTiles; column++)
            {
                int mapIndex = column + row * gameMap.WidthInTiles;
                int terrainTileOffset = terrainLayer.TileMap[mapIndex];
                int? overlayTileId = null;

                if (overlayLayer is not null && overlayTileIds is not null)
                {
                    int overlayTileOffset = overlayLayer.TileMap[mapIndex];
                    if (overlayTileOffset != 0)
                    {
                        overlayTileId = overlayTileIds[overlayTileOffset];
                    }
                }

                gameMap.Tiles[column, row] = new MapTile
                {
                    Terrain = terrainLayer.TerrainAttributes.GetTerrainAttribute(column, row).ToShared(),
                    TerrainTileId = terrainTileIds[terrainTileOffset],
                    OverlayTileId = overlayTileId,
                };
            }
        }

        return gameMap;
    }
}
