using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Render;

/// <summary>Infers stone quays and enclosed canals for the city palette without changing movement flags.</summary>
internal static class CityTerrain
{
    /// <summary>Returns a visual classification for each blocked cell, including narrow non-navigable drains.</summary>
    internal static TerrainAttribute Classify(GameMap map, int x, int y)
    {
        var type = map.Tiles[x, y].Terrain;
        if (type != TerrainAttribute.NoGo) return type;

        bool Drain(int u, int v) => u >= 0 && u < map.WidthInTiles && v >= 0 && v < map.HeightInTiles &&
            map.Tiles[u, v].Terrain == TerrainAttribute.NoGo;
        bool Water(int u, int v) => u >= 0 && u < map.WidthInTiles && v >= 0 && v < map.HeightInTiles &&
            map.Tiles[u, v].Terrain is >= TerrainAttribute.ShallowWater and <= TerrainAttribute.DeepWater;

        // A post in the water should not turn into a dry island.
        if (Water(x - 1, y) && Water(x + 1, y) || Water(x, y - 1) && Water(x, y + 1))
            return TerrainAttribute.MediumWater;

        // Enclosed strips have a channel down the middle and a retaining wall on each bank.
        bool horizontal = Drain(x - 1, y) && Drain(x + 1, y);
        bool vertical = Drain(x, y - 1) && Drain(x, y + 1);
        if (horizontal && vertical) return TerrainAttribute.DeepWater;
        if (horizontal && Drain(x, y + 1) && Drain(x, y + 2)) return TerrainAttribute.CliffSouth;
        if (horizontal && Drain(x, y - 1) && Drain(x, y - 2)) return TerrainAttribute.CliffNorth;
        if (vertical && Drain(x + 1, y) && Drain(x + 2, y)) return TerrainAttribute.CliffEast;
        if (vertical && Drain(x - 1, y) && Drain(x - 2, y)) return TerrainAttribute.CliffWest;

        return TerrainAttribute.NoGo;
    }
}
