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
/// Draws the industrial main menu and owns its generated textures.
/// </summary>
internal sealed class IndustrialMenuRenderer : IDisposable
{
    private const int ButtonWidth = 420;
    private const int ButtonHeight = 50;
    private const int ButtonSpacing = 9;

    /// <summary>
    /// The reference Y coordinate of the first menu button.
    /// </summary>
    /// <remarks>
    /// The button block grows downwards as entries are added, while the status plate sits at a
    /// fixed height. This value therefore has to leave room for every entry: with the current
    /// seven, the block ends above <see cref="StatusPlateY"/>.
    /// </remarks>
    private const int FirstButtonY = 210;

    /// <summary>The reference Y coordinate of the status plate below the buttons.</summary>
    private const int StatusPlateY = 635;

    /// <summary>The reference height of the status plate.</summary>
    private const int StatusPlateHeight = 38;

    /// <summary>The smallest reference width of the status plate.</summary>
    private const int MinimumStatusPlateWidth = 310;

    private readonly Texture2D _pixel;
    private readonly Texture2D _background;
    private readonly Texture2D _button;
    private readonly Texture2D _hoveredButton;

    /// <summary>
    /// Creates the reusable procedural menu graphics.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    /// <param name="content">The content manager used to load the background texture.</param>
    public IndustrialMenuRenderer(GraphicsDevice graphicsDevice, ContentManager content)
    {
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _background = content.Load<Texture2D>("IndustrialBackground");
        _button = IndustrialTextureFactory.CreateButton(graphicsDevice, ButtonWidth, ButtonHeight, false);
        _hoveredButton = IndustrialTextureFactory.CreateButton(graphicsDevice, ButtonWidth, ButtonHeight, true);
    }

    /// <summary>
    /// Calculates the screen bounds of one menu button.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based menu item index.</param>
    /// <returns>The button rectangle in screen coordinates.</returns>
    public static Rectangle GetButtonBounds(UiMetrics metrics, int index)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int width = (int)(ButtonWidth * scale);
        int height = (int)(ButtonHeight * scale);
        int spacing = (int)(ButtonSpacing * scale);
        int x = (metrics.Viewport.Width - width) / 2;
        int top = IndustrialUiPrimitives.GetCanvasTop(metrics);
        int y = top + (int)(FirstButtonY * scale) + index * (height + spacing);
        return new Rectangle(x, y, width, height);
    }

    /// <summary>
    /// Calculates the bounds of the status plate below the menu buttons.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The status plate rectangle at its smallest width.</returns>
    /// <remarks>
    /// A long status widens the plate sideways, never vertically, so this band is what the
    /// buttons have to stay clear of.
    /// </remarks>
    public static Rectangle GetStatusPlateBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int plateWidth = (int)(MinimumStatusPlateWidth * scale);
        return new Rectangle(
            (metrics.Viewport.Width - plateWidth) / 2,
            IndustrialUiPrimitives.GetCanvasTop(metrics) + (int)(StatusPlateY * scale),
            plateWidth,
            (int)(StatusPlateHeight * scale));
    }

    /// <summary>
    /// Draws the complete main menu.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used for rendering.</param>
    /// <param name="font">The menu font.</param>
    /// <param name="menuItems">The menu item labels.</param>
    /// <param name="statusText">The current status message.</param>
    /// <param name="loadingProgress">The optional asset-loading fraction.</param>
    /// <param name="mousePosition">The mouse position in screen coordinates.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    public void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        IReadOnlyList<string> menuItems,
        string statusText,
        float? loadingProgress,
        Point mousePosition,
        UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int contentHeight = (int)(IndustrialUiPrimitives.ReferenceCanvasHeight * scale);
        int contentTop = (metrics.Viewport.Height - contentHeight) / 2;

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(_background, new Rectangle(0, 0, metrics.Viewport.Width, metrics.Viewport.Height), Color.White);
        DrawVignette(spriteBatch, metrics.Viewport);
        DrawTitle(spriteBatch, font, metrics, contentTop);

        for (int i = 0; i < menuItems.Count; i++)
        {
            Rectangle bounds = GetButtonBounds(metrics, i);
            bool isHovered = bounds.Contains(mousePosition);
            UiPointer.Hand |= isHovered;
            DrawButton(spriteBatch, font, menuItems[i], bounds, isHovered, scale);
        }

        DrawStatus(spriteBatch, font, statusText, loadingProgress, metrics, contentTop);
        spriteBatch.End();
    }

    /// <summary>
    /// Releases the generated textures.
    /// </summary>
    public void Dispose()
    {
        _hoveredButton.Dispose();
        _button.Dispose();
    }

    /// <summary>
    /// Draws the layered, hot-metal title treatment.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The menu font.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="contentTop">The top edge of the scaled reference canvas.</param>
    private void DrawTitle(
        SpriteBatch spriteBatch,
        SpriteFont font,
        UiMetrics metrics,
        int contentTop)
    {
        float scale = metrics.Scale;
        const string title = "CRUSH, CONQUER AND EXTERMINATE";
        float titleScale = 1.18f * scale;
        Vector2 titleSize = font.MeasureString(title) * titleScale;
        Vector2 position = new((metrics.Viewport.Width - titleSize.X) / 2, contentTop + 112 * scale);

        int horizontalPadding = (int)(28 * scale);
        int verticalPadding = (int)(13 * scale);
        var plate = new Rectangle(
            (int)position.X - horizontalPadding,
            (int)position.Y - verticalPadding,
            (int)titleSize.X + horizontalPadding * 2,
            (int)titleSize.Y + verticalPadding * 2);
        var plateShadow = new Rectangle(
            plate.X + (int)(6 * scale),
            plate.Y + (int)(7 * scale),
            plate.Width,
            plate.Height);
        int borderThickness = Math.Max(1, (int)(2 * scale));

        spriteBatch.Draw(_pixel, plateShadow, new Color(0, 0, 0, 145));
        spriteBatch.Draw(_pixel, plate, new Color(6, 13, 18, 218));
        spriteBatch.Draw(
            _pixel,
            new Rectangle(plate.X, plate.Y, plate.Width, borderThickness),
            new Color(80, 121, 139, 210));
        spriteBatch.Draw(
            _pixel,
            new Rectangle(plate.X, plate.Bottom - borderThickness, plate.Width, borderThickness),
            new Color(29, 55, 68, 230));
        spriteBatch.Draw(
            _pixel,
            new Rectangle(plate.X, plate.Y, borderThickness, plate.Height),
            new Color(45, 76, 90, 190));
        spriteBatch.Draw(
            _pixel,
            new Rectangle(plate.Right - borderThickness, plate.Y, borderThickness, plate.Height),
            new Color(45, 76, 90, 190));

        spriteBatch.DrawString(font, title, position + new Vector2(5, 7) * scale, new Color(12, 5, 3), 0, Vector2.Zero, titleScale, SpriteEffects.None, 0);
        spriteBatch.DrawString(font, title, position + new Vector2(0, 3) * scale, new Color(91, 19, 8), 0, Vector2.Zero, titleScale, SpriteEffects.None, 0);
        spriteBatch.DrawString(font, title, position, new Color(224, 62, 22), 0, Vector2.Zero, titleScale, SpriteEffects.None, 0);
        spriteBatch.DrawString(font, title, position + new Vector2(0, -1) * scale, new Color(255, 125, 44), 0, Vector2.Zero, titleScale, SpriteEffects.None, 0);

        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "REAL TIME STRATEGY",
            new Rectangle(0, 0, metrics.Viewport.Width, metrics.Viewport.Height),
            contentTop + 184 * scale,
            0.58f * scale,
            new Color(176, 182, 178));
    }

    /// <summary>
    /// Draws one textured menu button and its label.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The menu font.</param>
    /// <param name="text">The button label.</param>
    /// <param name="bounds">The button bounds.</param>
    /// <param name="isHovered">Whether the mouse is over the button.</param>
    private void DrawButton(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string text,
        Rectangle bounds,
        bool isHovered,
        float scale)
    {
        Rectangle shadow = new(bounds.X + (int)(5 * scale), bounds.Y + (int)(6 * scale), bounds.Width, bounds.Height);
        spriteBatch.Draw(_button, shadow, new Color(0, 0, 0, 150));
        spriteBatch.Draw(isHovered ? _hoveredButton : _button, bounds, Color.White);

        string displayText = GameText.Get(text).ToUpperInvariant();
        float textScale = 0.72f * scale;
        Vector2 textSize = font.MeasureString(displayText) * textScale;
        Vector2 textPosition = new(
            bounds.Center.X - textSize.X / 2,
            bounds.Center.Y - textSize.Y / 2);
        Color shadowColor = new(3, 5, 4, 220);
        Color textColor = isHovered ? IndustrialPalette.ButtonLabelHovered : IndustrialPalette.ButtonLabel;
        spriteBatch.DrawString(font, displayText, textPosition + new Vector2(2, 2) * scale, shadowColor, 0, Vector2.Zero, textScale, SpriteEffects.None, 0);
        spriteBatch.DrawString(font, displayText, textPosition, textColor, 0, Vector2.Zero, textScale, SpriteEffects.None, 0);
    }

    /// <summary>
    /// Draws the status text on a subdued metal plaque.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The menu font.</param>
    /// <param name="statusText">The status message.</param>
    /// <param name="loadingProgress">The optional asset-loading fraction.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="contentTop">The top edge of the scaled reference canvas.</param>
    private void DrawStatus(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string statusText,
        float? loadingProgress,
        UiMetrics metrics,
        int contentTop)
    {
        float scale = metrics.Scale;
        float textScale = 0.52f * scale;
        statusText = GameText.Get(statusText);
        Vector2 size = font.MeasureString(statusText) * textScale;
        Rectangle plate = GetStatusPlateBounds(new UiMetrics(metrics.Viewport, scale));
        int plateWidth = Math.Max(plate.Width, (int)size.X + (int)(42 * scale));
        plate = new Rectangle(
            (metrics.Viewport.Width - plateWidth) / 2,
            plate.Y,
            plateWidth,
            plate.Height);

        spriteBatch.Draw(_pixel, plate, new Color(7, 11, 10, 205));
        spriteBatch.Draw(_pixel, new Rectangle(plate.X, plate.Y, plate.Width, Math.Max(1, (int)(2 * scale))), new Color(107, 100, 72));
        spriteBatch.Draw(_pixel, new Rectangle(plate.X, plate.Bottom - 1, plate.Width, 1), new Color(31, 37, 33));
        float textY = plate.Center.Y - size.Y / 2;
        if (loadingProgress is float progress)
        {
            textY -= 4 * scale;
            int horizontalInset = Math.Max(1, (int)(10 * scale));
            int barHeight = Math.Max(2, (int)(4 * scale));
            var track = new Rectangle(
                plate.X + horizontalInset,
                plate.Bottom - barHeight - Math.Max(2, (int)(5 * scale)),
                plate.Width - horizontalInset * 2,
                barHeight);
            spriteBatch.Draw(_pixel, track, new Color(24, 29, 25, 240));
            int fillWidth = GetProgressFillWidth(track.Width, progress);
            if (fillWidth > 0)
            {
                spriteBatch.Draw(
                    _pixel,
                    new Rectangle(track.X, track.Y, fillWidth, track.Height),
                    new Color(205, 103, 28));
            }
        }

        spriteBatch.DrawString(
            font,
            statusText,
            new Vector2(plate.Center.X - size.X / 2, textY),
            new Color(155, 161, 143),
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }

    /// <summary>Calculates the filled pixel width of a progress-bar track.</summary>
    /// <param name="trackWidth">The available track width.</param>
    /// <param name="progress">The completed fraction from zero to one.</param>
    /// <returns>The number of pixels that should be filled.</returns>
    internal static int GetProgressFillWidth(int trackWidth, float progress)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(trackWidth);
        if (progress is < 0f or > 1f || float.IsNaN(progress))
        {
            throw new ArgumentOutOfRangeException(nameof(progress));
        }

        return (int)MathF.Round(trackWidth * progress);
    }

    /// <summary>
    /// Draws dark translucent bands around the edges of the viewport.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="viewport">The current viewport.</param>
    private void DrawVignette(SpriteBatch spriteBatch, Viewport viewport)
    {
        const int bands = 9;
        int bandWidth = Math.Max(1, viewport.Width / 55);
        int bandHeight = Math.Max(1, viewport.Height / 34);
        for (int i = 0; i < bands; i++)
        {
            byte alpha = (byte)(11 + (bands - i) * 5);
            Color shade = new(0, 0, 0, (int)alpha);
            spriteBatch.Draw(_pixel, new Rectangle(i * bandWidth, 0, bandWidth, viewport.Height), shade);
            spriteBatch.Draw(_pixel, new Rectangle(viewport.Width - (i + 1) * bandWidth, 0, bandWidth, viewport.Height), shade);
            spriteBatch.Draw(_pixel, new Rectangle(0, i * bandHeight, viewport.Width, bandHeight), shade);
            spriteBatch.Draw(_pixel, new Rectangle(0, viewport.Height - (i + 1) * bandHeight, viewport.Width, bandHeight), shade);
        }
    }
}
