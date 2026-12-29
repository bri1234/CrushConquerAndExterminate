using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>Shares the lobby and minimap color key without loading full-resolution material sets.</summary>
internal static class TerrainOverview
{
    /// <summary>Draws the selected map with the caller's independent horizontal and vertical scales.</summary>
    internal static void Draw(SpriteBatch batch, RenderableLevel level, Rectangle world, Point size, TerrainStyle style)
    {
        var transform = Matrix.CreateScale(size.X / (float)world.Width, size.Y / (float)world.Height, 1);
        using var colors = style == TerrainStyle.MapArtwork ? null : Create(batch.GraphicsDevice, level.Level.Map, style);
        batch.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: transform);
        try
        {
            if (colors is null)
            {
                ModelView previous = level.ModelView;
                try
                {
                    level.ModelView = previous with { Terrain = null };
                    level.Draw(batch, world, drawEntities: false);
                }
                finally
                {
                    level.ModelView = previous;
                }
            }
            else
            {
                batch.Draw(colors, new Rectangle(-world.X, -world.Y, level.Level.Map.WidthInPixels,
                    level.Level.Map.HeightInPixels), Color.White);
            }
        }
        finally
        {
            batch.End();
        }
    }

    /// <summary>Uses the same classification as the surface shader with one texel per cell.</summary>
    private static Texture2D Create(GraphicsDevice device, GameMap map, TerrainStyle style)
    {
        Color ground = style.Ground();
        Color shallows = style.Shallows();
        Color road = style.Road();
        Color deep = style.IsClassic() ? Color.Lerp(shallows, Color.Black, .26f) : new Color(14, 33, 47);
        var pixels = new Color[map.WidthInTiles * map.HeightInTiles];
        for (int y = 0; y < map.HeightInTiles; y++)
        {
            for (int x = 0; x < map.WidthInTiles; x++)
            {
                var type = TerrainLayout.VisualType(map, x, y, style);
                Color surface = TerrainLayout.Surface(type, style);
                Color color = type switch
                {
                    TerrainAttribute.Trees => new Color(65, 81, 33),
                    TerrainAttribute.NoGo or TerrainAttribute.Underground => new Color(42, 38, 36),
                    TerrainAttribute.Impassable => Color.Lerp(ground, Color.Black, .59f),
                    _ when surface.G > 0 => Color.Lerp(shallows, deep, surface.B / 330f),
                    _ when surface.R > 0 => road,
                    _ => Color.Lerp(ground, Color.Black, surface.A / 720f),
                };
                pixels[y * map.WidthInTiles + x] = color;
            }
        }

        var texture = new Texture2D(device, map.WidthInTiles, map.HeightInTiles);
        texture.SetData(pixels);
        return texture;
    }
}
