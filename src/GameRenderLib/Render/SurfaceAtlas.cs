using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Ground marks and exposed oil share one filtered texture, independent of transient particles.</summary>
internal static class SurfaceAtlas
{
    internal static readonly Rectangle Oil = new(0, 128, 256, 128);
    internal static readonly Rectangle Ripple = new(128, 0, 128, 128);

    /// <summary>Builds the ground sprites once per level, including smaller versions for distant views.</summary>
    internal static Texture2D Create(GraphicsDevice device)
    {
        const int side = 256;
        var pixels = new Color[side * side];
        ParticleAtlas.WriteMasks(pixels, side);

        for (int y = 0; y < Oil.Height; y++)
        {
            for (int x = 0; x < Oil.Width; x++)
            {
                float u = (x + .5f) * 2 / Oil.Width - 1;
                float v = (y + .5f) * 2 / Oil.Height - 1;
                pixels[(Oil.Y + y) * side + x] = OilPixel(u * (78f / 64), v * (51f / 42));
            }
        }

        for (int y = 0; y < Ripple.Height; y++)
        {
            for (int x = 0; x < Ripple.Width; x++)
            {
                float u = (x + .5f) * 2 / Ripple.Width - 1;
                float v = (y + .5f) * 2 / Ripple.Height - 1;
                float radius = MathF.Sqrt(u * u + v * v);
                float band = Math.Max(0, 1 - MathF.Abs(radius - .86f) * 8);
                pixels[y * side + Ripple.X + x] = Color.White * (band * (.7f - .3f * v));
            }
        }

        return MipTexture.Upload(device, pixels, side);
    }

    /// <summary>Separates the black pool from the ground with a rough, sunlit lip and a cool reflected edge.</summary>
    private static Color OilPixel(float x, float y)
    {
        float noise = ParticleAtlas.Turbulence(x, y);
        float radius = MathF.Sqrt(x * x + y * y);
        float edge = radius - .1f * noise;
        if (edge >= 1.02f) return Color.Transparent;

        float grain = ParticleAtlas.Turbulence(x * 4, y * 4);
        float light = Math.Clamp(.59f - y * .44f + x * .19f + grain * .32f, 0, 1);
        Color bank = Color.Lerp(new Color(115, 77, 42), new Color(255, 222, 151), light);
        float crest = Math.Clamp((.91f - edge + .045f * grain) * 10, 0, 1);
        Color soil = Color.Lerp(new Color(32, 21, 17), bank, crest);

        float sheen = Math.Clamp((edge - .47f) * 4, 0, 1);
        float glint = Math.Max(0, ParticleAtlas.Turbulence(x * .75f, y * 4) - .42f);
        Color oil = Color.Lerp(new Color(4, 6, 10), new Color(32, 48, 65), Math.Clamp(sheen * light + .35f * glint, 0, 1));
        float reflection = Math.Max(0, 1 - MathF.Abs(edge - .685f) * 25);
        oil = Color.Lerp(oil, new Color(157, 213, 230), reflection * (.15f + .85f * light));

        float shore = Math.Clamp((edge - .716f) * 28, 0, 1);
        float opacity = Math.Clamp((1.02f - edge) * 6, 0, 1);
        return Color.Lerp(oil, soil, shore) * opacity;
    }
}
