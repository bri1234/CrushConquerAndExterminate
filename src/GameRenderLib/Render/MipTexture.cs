using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Creates filtered square textures for terrain and ground sprites.</summary>
internal static class MipTexture
{
    /// <summary>Uploads the base image and its box-filtered mip chain on the graphics thread.</summary>
    internal static Texture2D Upload(GraphicsDevice device, Color[] pixels, int side,
        Action<Color[], int>? prepareLevel = null)
    {
        var texture = new Texture2D(device, side, side, true, SurfaceFormat.Color);
        for (int level = 0; level < texture.LevelCount; level++)
        {
            prepareLevel?.Invoke(pixels, side);
            texture.SetData(level, null, pixels, 0, pixels.Length);
            if (side == 1) break;
            pixels = Reduce(pixels, side);
            side /= 2;
        }

        return texture;
    }

    /// <summary>Halves a square texture, including translucent edges and odd-sized levels.</summary>
    internal static Color[] Reduce(Color[] data, int side)
    {
        int width = side / 2;
        var result = new Color[width * width];
        for (int y = 0; y < width; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = 2 * (y * side + x);
                result[y * width + x] = Color.Lerp(Color.Lerp(data[i], data[i + 1], .5f),
                    Color.Lerp(data[i + side], data[i + side + 1], .5f), .5f);
            }
        }

        return result;
    }
}
