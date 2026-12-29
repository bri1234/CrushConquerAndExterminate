using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>One resident terrain style. The two atlases include filtered levels for distant views.</summary>
internal sealed class TerrainArt : IDisposable
{
    internal Texture2D Materials { get; }
    internal Vector3[] MaterialMeans { get; } = new Vector3[4];
    internal Texture2D Props { get; }
    internal bool Low { get; }
    internal TerrainStyle Style { get; }

    /// <summary>Loads straight-alpha renders into a single premultiplied sheet to batch scenery by depth.</summary>
    internal TerrainArt(GraphicsDevice device, TerrainStyle style, bool low)
    {
        Style = style;
        Low = low;
        using var sheet = Texture2D.FromFile(device, Path.Combine(style.Folder(), "Materials.png"));
        if (sheet.Width != sheet.Height || sheet.Width % 2 != 0)
        {
            throw new InvalidDataException("Expected a square sheet of four equally sized materials.");
        }

        int size = low ? 768 : 1536;
        var pixels = new Color[size * size];
        foreach (var kind in Enum.GetValues<SceneryKind>())
        {
            using var image = Texture2D.FromFile(device, Path.Combine(style.Folder(), kind + ".png"), PrepareAlpha);
            Rectangle region = Source(kind);
            int side = image.Width;
            if (side != image.Height || side != region.Width * (low ? 2 : 1))
            {
                throw new InvalidDataException($"Unexpected {kind} dimensions in {style}.");
            }

            var data = new Color[side * side];
            image.GetData(data);
            if (low) data = MipTexture.Reduce(data, side);
            for (int row = 0; row < region.Height; row++)
            {
                Array.Copy(data, row * region.Width, pixels, (row + region.Y) * size + region.X, region.Width);
            }
        }

        var swatches = new Color[sheet.Width * sheet.Width];
        sheet.GetData(swatches);
        for (int i = 0; i < MaterialMeans.Length; i++)
        {
            MaterialMeans[i] = SwatchMean(swatches, sheet.Width, i);
        }

        if (low) swatches = MipTexture.Reduce(swatches, sheet.Width);
        Materials = MipTexture.Upload(device, swatches, low ? sheet.Width / 2 : sheet.Width, EncodeDetail);
        Props = MipTexture.Upload(device, pixels, size);
    }

    /// <summary>Estimates a swatch's average colour for contrast-preserving blends between independent samples.</summary>
    private static Vector3 SwatchMean(Color[] pixels, int width, int index)
    {
        int side = width / 2;
        int offset = (index % 2 + index / 2 * width) * side;
        Vector3 sum = Vector3.Zero;
        const int samples = 48;
        for (int y = 0; y < samples; y++)
        {
            int row = offset + (2 * y + 1) * side / (2 * samples) * width;
            for (int x = 0; x < samples; x++)
            {
                sum += pixels[row + (2 * x + 1) * side / (2 * samples)].ToVector3();
            }
        }

        return sum / (samples * samples);
    }

    /// <summary>Places the three large objects in separate quadrants and the small ones in the fourth.</summary>
    internal Rectangle Source(SceneryKind kind)
    {
        int side = Low ? 384 : 768;
        return kind switch
        {
            SceneryKind.Cliff => new Rectangle(0, 0, side, side),
            SceneryKind.Station => new Rectangle(side, 0, side, side),
            SceneryKind.Tree => new Rectangle(0, side, side, side),
            _ => new Rectangle(side + (kind - SceneryKind.Rocks) % 3 * (side / 3),
                side + (kind - SceneryKind.Rocks) / 3 * (side / 3), side / 3, side / 3),
        };
    }

    /// <summary>Softens only translucent shadow catcher pixels before premultiplication.</summary>
    private static void PrepareAlpha(byte[] pixels)
    {
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < 255 && pixels[i] < 6 && pixels[i + 1] < 6 && pixels[i + 2] < 6)
            {
                pixels[i + 3] = (byte)(pixels[i + 3] * .46f);
            }
        }

        DefaultColorProcessors.PremultiplyAlpha(pixels);
    }

    /// <summary>Stores signed luminance detail in the unused alpha channel of each opaque material mip.</summary>
    internal static void EncodeDetail(Color[] pixels, int side)
    {
        // Four neighbours form a low-pass reference. Never sample across material boundaries.
        static int Luminance(Color color) => color.R + 2 * color.G + color.B;

        int split = side / 2;
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int i = y * side + x;
                if (x == 0 || y == 0 || x == side - 1 || y == side - 1 ||
                    x == split - 1 || x == split || y == split - 1 || y == split)
                {
                    pixels[i].A = 128;
                    continue;
                }

                int neighbours = Luminance(pixels[i - 1]) + Luminance(pixels[i + 1])
                    + Luminance(pixels[i - side]) + Luminance(pixels[i + side]);
                int detail = (4 * Luminance(pixels[i]) - neighbours) / 16;
                pixels[i].A = (byte)Math.Clamp(128 + detail, 0, 255);
            }
        }
    }

    /// <summary>Releases both atlases on style change or exit.</summary>
    public void Dispose()
    {
        Materials.Dispose();
        Props.Dispose();
    }
}
