/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>
/// Draws application and third-party credits in the industrial interface style.
/// </summary>
internal sealed class CreditsScreenRenderer : IDisposable
{
    private const int ButtonWidth = 420;
    private const int ButtonHeight = 56;

    private readonly Texture2D _pixel;
    private readonly Texture2D _background;
    private readonly Texture2D _button;
    private readonly Texture2D _hoveredButton;

    /// <summary>
    /// Creates the textures used by the credits screen.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    /// <param name="content">The content manager used to load the background.</param>
    internal CreditsScreenRenderer(GraphicsDevice graphicsDevice, ContentManager content)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(content);

        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _background = content.Load<Texture2D>("IndustrialBackground");
        _button = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ButtonWidth,
            ButtonHeight,
            hovered: false);
        _hoveredButton = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ButtonWidth,
            ButtonHeight,
            hovered: true);
    }

    /// <summary>
    /// Gets the back-button bounds for the active viewport.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The back-button rectangle.</returns>
    internal static Rectangle GetBackButtonBounds(UiMetrics metrics) =>
        IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(430, 570, ButtonWidth, ButtonHeight));

    /// <summary>
    /// Draws the complete credits screen.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used for rendering.</param>
    /// <param name="font">The font used for credit text.</param>
    /// <param name="mousePosition">The mouse position in screen coordinates.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        GameDisplayScale.Validate(metrics.Scale);

        Rectangle canvas = IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(0, 0, 1280, 720));
        Rectangle panel = IndustrialUiPrimitives.ScaleRectangle(
            metrics,
            new Rectangle(220, 232, 840, 240));
        Rectangle backButton = GetBackButtonBounds(metrics);

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(
            _background,
            new Rectangle(0, 0, metrics.Viewport.Width, metrics.Viewport.Height),
            Color.White);
        spriteBatch.Draw(
            _pixel,
            new Rectangle(0, 0, metrics.Viewport.Width, metrics.Viewport.Height),
            new Color(1, 8, 12, 180));

        DrawHeading(spriteBatch, font, canvas, metrics.Scale);
        DrawFontCredits(spriteBatch, font, panel, metrics.Scale);
        DrawBackButton(
            spriteBatch,
            font,
            backButton,
            backButton.Contains(mousePosition),
            metrics.Scale);
        spriteBatch.End();
    }

    /// <summary>
    /// Releases textures owned by the credits screen.
    /// </summary>
    public void Dispose()
    {
        _hoveredButton.Dispose();
        _button.Dispose();
    }

    /// <summary>
    /// Draws the credits title.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used for the title.</param>
    /// <param name="canvas">The scaled interface canvas.</param>
    /// <param name="scale">The interface scale.</param>
    private static void DrawHeading(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Rectangle canvas,
        float scale)
    {
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "CREDITS",
            canvas,
            canvas.Y + 92 * scale,
            1.08f * scale,
            IndustrialPalette.Accent);
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "THIRD-PARTY ATTRIBUTIONS",
            canvas,
            canvas.Y + 145 * scale,
            0.42f * scale,
            IndustrialPalette.TextMuted);
    }

    /// <summary>
    /// Draws the attribution for the bundled interface font.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used for the credits.</param>
    /// <param name="panel">The panel bounds.</param>
    /// <param name="scale">The interface scale.</param>
    private void DrawFontCredits(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Rectangle panel,
        float scale)
    {
        spriteBatch.Draw(_pixel, panel, new Color(6, 18, 25, 235));
        IndustrialUiPrimitives.DrawBorder(
            spriteBatch,
            _pixel,
            panel,
            Math.Max(1, (int)(2 * scale)),
            new Color(64, 121, 142));

        IndustrialUiPrimitives.DrawCenteredText(spriteBatch, font, "Roboto", panel,
            panel.Y + 48 * scale, 0.75f * scale, IndustrialPalette.ButtonLabelHovered);
        IndustrialUiPrimitives.DrawCenteredText(spriteBatch, font, "Copyright 2011 The Roboto Project Authors",
            panel, panel.Y + 116 * scale, 0.52f * scale, Color.White);
        IndustrialUiPrimitives.DrawCenteredText(spriteBatch, font, "SIL Open Font License 1.1",
            panel, panel.Y + 157 * scale, 0.46f * scale, IndustrialPalette.TextMuted);
    }

    /// <summary>
    /// Draws the button that returns to the main menu.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The button font.</param>
    /// <param name="bounds">The button bounds.</param>
    /// <param name="hovered">Whether the mouse is over the button.</param>
    /// <param name="scale">The interface scale.</param>
    private void DrawBackButton(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Rectangle bounds,
        bool hovered,
        float scale)
    {
        var shadow = new Rectangle(
            bounds.X + (int)(5 * scale),
            bounds.Y + (int)(6 * scale),
            bounds.Width,
            bounds.Height);
        spriteBatch.Draw(_button, shadow, new Color(0, 0, 0, 150));
        spriteBatch.Draw(hovered ? _hoveredButton : _button, bounds, Color.White);

        string label = GameText.Get("BACK");
        float textScale = 0.72f * scale;
        Vector2 textSize = font.MeasureString(label) * textScale;
        var textPosition = new Vector2(
            bounds.Center.X - textSize.X / 2,
            bounds.Center.Y - textSize.Y / 2);
        spriteBatch.DrawString(
            font,
            label,
            textPosition,
            hovered ? Color.White : IndustrialPalette.ButtonLabel,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }
}
