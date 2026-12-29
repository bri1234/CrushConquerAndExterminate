using GameApp.Application;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>Draws the controls used to configure one bot arena run.</summary>
internal sealed class BotArenaSetupRenderer(GraphicsDevice graphicsDevice)
{
    private readonly Texture2D _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);

    /// <summary>Gets the clickable bounds of one setting row.</summary>
    internal static Rectangle GetRowBounds(UiMetrics metrics, int row) =>
        IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(230, 128 + row * 47, 820, 40));

    /// <summary>Gets the clickable bounds of Start or Back.</summary>
    internal static Rectangle GetActionBounds(UiMetrics metrics, int index) =>
        IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(405 + index * 245, 602, 220, 54));

    /// <summary>Draws the current settings and validation status.</summary>
    internal void Draw(SpriteBatch spriteBatch, SpriteFont font, BotArenaSetupState state,
        string status, Point mousePosition, UiMetrics metrics)
    {
        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(_pixel, metrics.Viewport.Bounds, new Color(13, 20, 24));
        IndustrialUiPrimitives.DrawPanel(spriteBatch, _pixel,
            IndustrialUiPrimitives.ScaleRectangle(metrics, new Rectangle(185, 35, 910, 645)),
            new Color(29, 39, 43), new Color(170, 190, 178), new Color(75, 112, 103),
            Math.Max(1, metrics.ScalePixels(2)), 1, metrics.ScalePixels(8));
        DrawText(spriteBatch, font, "BOT ARENA SETUP", 235, 69, metrics, Color.White, 1.05f);
        DrawText(spriteBatch, font, "Click a choice to cycle it. Right click cycles backward.",
            235, 102, metrics, new Color(178, 194, 188), 0.68f);

        for (int row = 0; row < state.VisibleSettings.Count; row++)
        {
            Rectangle bounds = GetRowBounds(metrics, row);
            (string label, string value) = state.GetSetting(row);
            bool hovered = bounds.Contains(mousePosition);
            bool focused = state.FocusedRow == row;
            spriteBatch.Draw(_pixel, bounds, focused ? new Color(67, 91, 87)
                : hovered ? new Color(57, 76, 72) : new Color(42, 56, 56));
            IndustrialUiPrimitives.DrawBorder(spriteBatch, _pixel, bounds, 1,
                focused ? new Color(224, 206, 139) : new Color(89, 120, 112));
            DrawText(spriteBatch, font, label, 244, 135 + row * 47, metrics, Color.White, 0.75f);
            DrawText(spriteBatch, font, Value(state, row, value), 602, 135 + row * 47, metrics,
                new Color(223, 209, 156), 0.75f);
        }

        DrawText(spriteBatch, font, status, 235, 566, metrics, new Color(232, 190, 129), 0.7f);
        DrawAction(spriteBatch, font, metrics, mousePosition, 0, "START ARENA");
        DrawAction(spriteBatch, font, metrics, mousePosition, 1, "BACK");
        spriteBatch.End();
    }

    /// <summary>Formats one setting value, including the caret of a focused numeric field.</summary>
    private static string Value(BotArenaSetupState state, int row, string value)
    {
        if (state.FocusedRow != row || state.FocusedInput is not { } input)
        {
            return state.IsTextInputRow(row) ? value : $"<  {GameText.Get(value)}  >";
        }

        return value.Insert(input.Caret, "|");
    }

    /// <summary>Draws one of the two action buttons.</summary>
    private void DrawAction(SpriteBatch spriteBatch, SpriteFont font, UiMetrics metrics,
        Point mousePosition, int index, string label)
    {
        Rectangle bounds = GetActionBounds(metrics, index);
        spriteBatch.Draw(_pixel, bounds, bounds.Contains(mousePosition)
            ? new Color(96, 112, 84) : new Color(68, 84, 71));
        IndustrialUiPrimitives.DrawBorder(spriteBatch, _pixel, bounds, 2, new Color(182, 198, 151));
        IndustrialUiPrimitives.DrawCenteredText(spriteBatch, font, label, bounds,
            bounds.Y + (bounds.Height - font.MeasureString(label).Y * metrics.Scale * 0.78f) / 2,
            metrics.Scale * 0.78f, Color.White);
    }

    /// <summary>Draws text at a point on the reference canvas.</summary>
    private static void DrawText(SpriteBatch spriteBatch, SpriteFont font, string text,
        int x, int y, UiMetrics metrics, Color color, float size) =>
        spriteBatch.DrawString(font, GameText.Get(text),
            new Vector2(IndustrialUiPrimitives.GetCanvasLeft(metrics) + x * metrics.Scale,
                IndustrialUiPrimitives.GetCanvasTop(metrics) + y * metrics.Scale),
            color, 0, Vector2.Zero, metrics.Scale * size, SpriteEffects.None, 0);
}
