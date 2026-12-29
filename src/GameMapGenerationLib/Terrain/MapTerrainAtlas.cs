using GameCoreLib.Enums;
using GameCoreLib.Helper;
using GameCoreLib.Map;

namespace GameMapGenerationLib.Terrain;

/// <summary>Supplies the same independent fallback tiles to bundled and converted maps.</summary>
internal static class MapTerrainAtlas
{
    /// <summary>Gives tools without a landscape renderer a small, independent terrain key.</summary>
    internal static ImportedGameLevelData Create(GameLevel level)
    {
        Color[] colors = [new(101, 123, 62), new(34, 81, 106), new(153, 116, 78), new(85, 65, 57),
            new(54, 85, 42), new(116, 88, 66), new(152, 140, 97)];
        int width = colors.Length * MapTile.WidthInPixels;
        var pixels = new byte[width * MapTile.HeightInPixels * 4];
        for (int y = 0; y < MapTile.HeightInPixels; y++)
        for (int x = 0; x < width; x++)
        {
            int offset = (y * width + x) * 4;
            Color color = colors[x / MapTile.WidthInPixels];
            pixels[offset] = color.R;
            pixels[offset + 1] = color.G;
            pixels[offset + 2] = color.B;
            pixels[offset + 3] = 255;
        }

        for (int y = 0; y < level.Map.HeightInTiles; y++)
        for (int x = 0; x < level.Map.WidthInTiles; x++)
        {
            level.Map.Tiles[x, y].OverlayTileId = null;
            level.Map.Tiles[x, y].TerrainTileId = level.Map.Tiles[x, y].Terrain switch
            {
                >= TerrainAttribute.ShallowWater and <= TerrainAttribute.DeepWater => 1,
                TerrainAttribute.Road => 2,
                >= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast => 3,
                TerrainAttribute.Trees => 4,
                TerrainAttribute.Impassable or TerrainAttribute.NoGo or TerrainAttribute.InfantryOnly => 5,
                >= TerrainAttribute.DownhillSouth and <= TerrainAttribute.DownhillSouthEast => 6,
                _ => 0,
            };
        }

        return new ImportedGameLevelData(level, width, MapTile.HeightInPixels, pixels);
    }
}
