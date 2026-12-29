using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Procedural particle masks shared by every emitter in a level.</summary>
internal static class ParticleAtlas
{
    internal const int Size = 64;
    internal static readonly Rectangle Cloud = new(0, 0, Size, Size);
    internal static readonly Rectangle Glow = new(Size, 0, Size, Size);
    internal static readonly Rectangle Ring = new(0, Size, Size, Size);
    internal static readonly Rectangle Chip = new(Size, Size, Size, Size);

    /// <summary>Builds premultiplied masks with transparent gutters for scaled drawing.</summary>
    internal static Texture2D Create(GraphicsDevice device)
    {
        const int stride = Size * 2;
        var pixels = new Color[stride * stride];
        WriteMasks(pixels, stride);
        var atlas = new Texture2D(device, stride, stride);
        atlas.SetData(pixels);
        return atlas;
    }

    /// <summary>Fills the upper-left 128 by 128 region of a particle or ground sprite sheet.</summary>
    internal static void WriteMasks(Color[] pixels, int stride)
    {
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float u = (x + .5f) * 2 / Size - 1;
                float v = (y + .5f) * 2 / Size - 1;
                float r = MathF.Sqrt(u * u + v * v);
                float soft = Math.Max(0, 1 - r);
                int i = y * stride + x;
                pixels[i] = CloudPixel(u, v, r);
                pixels[i + Size] = Color.White * (soft * soft * (1 + 2 * r));
                pixels[i + Size * stride] = Color.White * Math.Max(0, 1 - MathF.Abs(r - .86f) * 15);
                if (MathF.Abs(u + .28f * v) < .68f && MathF.Abs(v) < .69f + .2f * u)
                {
                    pixels[i + Size * (stride + 1)] = v < -.32f ? Color.White : new Color(120, 115, 113);
                }
            }
        }
    }

    /// <summary>Breaks up the silhouette and gives the billows some internal density variation.</summary>
    private static Color CloudPixel(float x, float y, float radius)
    {
        float turbulence = Turbulence(x, y);
        float edge = Math.Clamp((.8f - radius + .1f * turbulence) * 4, 0, 1);
        float density = edge * (.74f + .14f * turbulence);
        return Color.White * density;
    }

    /// <summary>Shares the irregular outline of the cloud mask with the oil surface.</summary>
    internal static float Turbulence(float x, float y) =>
        MathF.Sin(10 * x + 3 * MathF.Sin(y * 5)) * MathF.Cos(y * 11 - x * 4)
        + .45f * MathF.Cos(26 * x + 7 * y) * MathF.Sin(22 * y)
        + .2f * MathF.Sin(49 * x - 12 * y) * MathF.Cos(45 * y);
}
