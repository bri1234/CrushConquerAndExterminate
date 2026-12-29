using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>Draws the shared selection controls and resolves their previous-value buttons.</summary>
internal static class ChoiceField
{
    /// <summary>Gets the button width for a field, leaving room for its value.</summary>
    private static int ButtonWidth(Rectangle bounds) => Math.Min(bounds.Width / 3, bounds.Height * 4 / 5);

    /// <summary>Left on the back arrow or right anywhere steps back. Other clicks advance.</summary>
    internal static int Direction(Rectangle bounds, Point point, bool rightClick) =>
        rightClick || bounds.Contains(point) && point.X < bounds.Left + ButtonWidth(bounds) ? -1 : 1;

    /// <summary>Draws an inset panel for a single action.</summary>
    internal static void DrawPanel(SpriteBatch batch, Texture2D pixel, Rectangle bounds, bool hovered)
    {
        batch.Draw(pixel, bounds, hovered ? new Color(31, 69, 82) : new Color(5, 17, 24));
        IndustrialUiPrimitives.DrawBorder(batch, pixel, bounds, 2,
            hovered ? IndustrialPalette.Accent : IndustrialPalette.BorderOuter);
    }

    /// <summary>Draws a localized or literal value, shrinking long names to fit the available space.</summary>
    internal static void DrawText(SpriteBatch batch, SpriteFont font, Rectangle bounds,
        string text, float scale, Color color)
    {
        if (text.Length == 0 || bounds.Width <= 4) return;

        Vector2 size = font.MeasureString(text);
        scale = Math.Min(scale, Math.Min((bounds.Width - 4) / size.X, bounds.Height / size.Y));
        batch.DrawString(font, text, bounds.Center.ToVector2() - size * scale / 2,
            color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    /// <summary>Draws an inset value with two raised arrows, a numeric stepper or a toggle.</summary>
    internal static void Draw(SpriteBatch batch, SpriteFont font, Texture2D pixel, Rectangle bounds,
        string text, float scale, bool hovered, bool numeric = false, bool? toggle = null, Color? swatch = null)
    {
        DrawPanel(batch, pixel, bounds, hovered);
        int width = ButtonWidth(bounds);
        Rectangle value = bounds;
        if (toggle is bool enabled)
        {
            var track = new Rectangle(bounds.Right - 2 * width, bounds.Y + bounds.Height / 4,
                width * 3 / 2, bounds.Height / 2);
            batch.Draw(pixel, track, enabled ? new Color(32, 132, 112) : IndustrialPalette.BorderInner);
            int size = track.Height;
            batch.Draw(pixel, new Rectangle(enabled ? track.Right - size : track.X, track.Y, size, size),
                enabled ? Color.White : IndustrialPalette.TextMuted);
            value.Width -= 2 * width;
        }
        else
        {
            DrawButton(batch, font, pixel, new Rectangle(bounds.X, bounds.Y, width, bounds.Height),
                numeric ? "-" : "<", hovered);
            DrawButton(batch, font, pixel, new Rectangle(bounds.Right - width, bounds.Y, width, bounds.Height),
                numeric ? "+" : ">", hovered);
            value.Inflate(-width, 0);
        }

        if (swatch is Color color)
        {
            int side = bounds.Height / 2;
            var chip = new Rectangle(value.X + 4, bounds.Center.Y - side / 2, side, side);
            batch.Draw(pixel, chip, color);
            IndustrialUiPrimitives.DrawBorder(batch, pixel, chip, 1, IndustrialPalette.TextPrimary);
            value.X += side + 6;
            value.Width -= side + 6;
        }

        DrawText(batch, font, value, text, scale, IndustrialPalette.TextPrimary);
    }

    /// <summary>Draws one raised end of a control.</summary>
    private static void DrawButton(SpriteBatch batch, SpriteFont font, Texture2D pixel,
        Rectangle bounds, string glyph, bool hovered)
    {
        bounds.Inflate(-1, -1);
        batch.Draw(pixel, bounds, hovered ? IndustrialPalette.Accent : IndustrialPalette.BorderInner);
        batch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, bounds.Width, 1), IndustrialPalette.BorderOuterBright);
        DrawText(batch, font, bounds, glyph, bounds.Height * 0.024f, Color.White);
    }
}
