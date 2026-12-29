using Microsoft.Xna.Framework;
using Xunit;

namespace GameSpriteExportApp.Tests;

/// <summary>Checks offline calibration without a game installation.</summary>
public sealed class SpriteMeasurementTests
{
    /// <summary>Retains the origin offset and ignores fully transparent margins.</summary>
    [Fact]
    public void BoundsIncludeLastOpaquePixel()
    {
        var pixels = new Color[20];
        pixels[6] = Color.White;
        pixels[13] = Color.White;
        Assert.Equal(new Rectangle(-3, -6, 3, 2), SpriteMeasurement.VisibleBounds(pixels, 5, new Point(-4, -7)));
        Assert.Equal(Rectangle.Empty, SpriteMeasurement.VisibleBounds(new Color[10], 5, Point.Zero));
    }

    /// <summary>Fits one scale to multiple headings while preserving the original pivot.</summary>
    [Fact]
    public void FitUsesOneScaleForAllDirections()
    {
        var fit = SpriteMeasurement.Fit([
            (new Rectangle(-8, -15, 20, 10), new Vector2(4, 2), new Vector2(0, -2)),
            (new Rectangle(-3, -20, 10, 20), new Vector2(2, 4), new Vector2(0, -2)),
        ]);
        Assert.Equal(5, fit.Scale);
        Assert.Equal(new Vector2(2, 0), fit.Offset);
    }
}
