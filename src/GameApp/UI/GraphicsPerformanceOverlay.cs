using GameApp.Application;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>Actions offered on the non-blocking performance notice.</summary>
internal enum GraphicsAdviceAction { Reduce, Decline, Never }

/// <summary>Shares the test and in-match notice layout across resolutions.</summary>
internal static class GraphicsPerformanceOverlay
{
    /// <summary>Keeps the notice away from the screen edges used for map scrolling.</summary>
    internal static Rectangle Panel(UiMetrics metrics)
    {
        int width = metrics.ScalePixels(560);
        return new Rectangle((metrics.Viewport.Width - width) / 2, metrics.ScalePixels(48),
            width, metrics.ScalePixels(98));
    }

    /// <summary>Returns the clickable rectangle of a response.</summary>
    internal static Rectangle Button(UiMetrics metrics, GraphicsAdviceAction action)
    {
        Rectangle panel = Panel(metrics);
        int x = panel.X + metrics.ScalePixels(16 + (int)action * 136);
        int width = metrics.ScalePixels(action == GraphicsAdviceAction.Never ? 256 : 120);
        return new Rectangle(x, panel.Y + metrics.ScalePixels(50), width, metrics.ScalePixels(34));
    }

    /// <summary>Provides a mouse alternative to the Escape key.</summary>
    internal static Rectangle CancelButton(UiMetrics metrics)
    {
        Rectangle panel = Panel(metrics);
        return new Rectangle(panel.Right - metrics.ScalePixels(184), panel.Y + metrics.ScalePixels(50),
            metrics.ScalePixels(168), metrics.ScalePixels(34));
    }

    /// <summary>Shows the active preset, overall progress and how to cancel.</summary>
    internal static void DrawTest(SpriteBatch batch, SpriteFont font, UiMetrics metrics, GraphicsBenchmark test, Point mouse)
    {
        Rectangle panel = Panel(metrics);
        Texture2D pixel = IndustrialUiTextures.GetWhitePixel(batch.GraphicsDevice);
        batch.Begin();
        DrawHeading(batch, font, pixel, metrics, GameText.Format("Graphics test: {0}  -  {1:0}%",
            GameText.Get(test.Quality.ToString()), test.Progress * 100));
        Rectangle cancel = CancelButton(metrics);
        UiPointer.Hand = cancel.Contains(mouse);
        ChoiceField.DrawPanel(batch, pixel, cancel, UiPointer.Hand);
        ChoiceField.DrawText(batch, font, cancel, GameText.Get("Cancel (Esc)"), 0.52f * metrics.Scale, IndustrialPalette.Accent);
        Rectangle message = new(panel.X + metrics.ScalePixels(12), cancel.Y,
            cancel.X - panel.X - metrics.ScalePixels(24), cancel.Height);
        ChoiceField.DrawText(batch, font, message, GameText.Get("Finding the best quality for 60 FPS"),
            0.55f * metrics.Scale, IndustrialPalette.TextPrimary);
        batch.Draw(pixel, new Rectangle(panel.X, panel.Bottom - metrics.ScalePixels(4),
            (int)(panel.Width * test.Progress), metrics.ScalePixels(4)), IndustrialPalette.Accent);
        batch.End();
    }

    /// <summary>Asks before lowering the current preset while the match continues.</summary>
    internal static void DrawAdvice(SpriteBatch batch, SpriteFont font, UiMetrics metrics, Point mouse, GraphicsQuality lower)
    {
        Texture2D pixel = IndustrialUiTextures.GetWhitePixel(batch.GraphicsDevice);
        batch.Begin();
        DrawHeading(batch, font, pixel, metrics, GameText.Format("Low FPS. Reduce graphics quality to {0}?",
            GameText.Get(lower.ToString())));
        foreach (var action in Enum.GetValues<GraphicsAdviceAction>())
        {
            string label = action switch
            {
                GraphicsAdviceAction.Reduce => "Yes",
                GraphicsAdviceAction.Decline => "No",
                _ => "Do not ask again",
            };
            Rectangle button = Button(metrics, action);
            bool hovered = button.Contains(mouse);
            UiPointer.Hand |= hovered;
            ChoiceField.DrawPanel(batch, pixel, button, hovered);
            ChoiceField.DrawText(batch, font, button, GameText.Get(label), 0.56f * metrics.Scale,
                hovered ? IndustrialPalette.Accent : IndustrialPalette.TextPrimary);
        }
        batch.End();
    }

    /// <summary>Draws the common backdrop and title.</summary>
    private static void DrawHeading(SpriteBatch batch, SpriteFont font, Texture2D pixel, UiMetrics metrics, string title)
    {
        Rectangle panel = Panel(metrics);
        ChoiceField.DrawPanel(batch, pixel, panel, false);
        panel.Inflate(-metrics.ScalePixels(12), 0);
        panel.Height = metrics.ScalePixels(48);
        ChoiceField.DrawText(batch, font, panel, title, 0.68f * metrics.Scale, IndustrialPalette.Accent);
    }
}
