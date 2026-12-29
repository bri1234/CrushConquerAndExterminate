using Microsoft.Xna.Framework;

namespace GameApp.UI;

/// <summary>Computes the same scaled bounds for drawing and hit testing.</summary>
internal static class DialogLayout
{
    /// <summary>Centers a reference-sized panel in the active viewport.</summary>
    internal static Rectangle CenterPanel(UiMetrics metrics, int referenceWidth, int referenceHeight)
    {
        GameDisplayScale.Validate(metrics.Scale);
        int width = metrics.ScalePixels(referenceWidth);
        int height = metrics.ScalePixels(referenceHeight);
        return new Rectangle(
            metrics.Viewport.X + (metrics.Viewport.Width - width) / 2,
            metrics.Viewport.Y + (metrics.Viewport.Height - height) / 2,
            width,
            height);
    }

    /// <summary>Positions a button within a centered horizontal row near the panel bottom.</summary>
    internal static Rectangle ButtonBounds(UiMetrics metrics, Rectangle panel, int referenceWidth,
        int referenceHeight, int index, int count, int referenceGap, int bottomOffset)
    {
        int width = metrics.ScalePixels(referenceWidth);
        int height = metrics.ScalePixels(referenceHeight);
        int gap = referenceGap == 0 ? 0 : metrics.ScalePixels(referenceGap);
        int rowWidth = width * count + gap * (count - 1);
        return new Rectangle(
            panel.Center.X - rowWidth / 2 + index * (width + gap),
            panel.Bottom - metrics.ScalePixels(bottomOffset),
            width,
            height);
    }
}
