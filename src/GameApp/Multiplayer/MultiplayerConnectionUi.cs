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

using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Owns and draws controls shared by the multiplayer setup and join screens.
/// </summary>
internal sealed class MultiplayerConnectionUi : IDisposable
{
    internal const int ButtonWidth = 310;
    internal const int ButtonHeight = 48;

    private readonly Texture2D _pixel;
    private readonly Texture2D _background;
    private readonly Texture2D _button;
    private readonly Texture2D _hoveredButton;

    /// <summary>Gets the white pixel used to draw panels and selection backgrounds.</summary>
    internal Texture2D WhitePixel => _pixel;

    /// <summary>
    /// Creates the shared connection-screen graphics.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    /// <param name="content">The content manager used to load the background.</param>
    internal MultiplayerConnectionUi(GraphicsDevice graphicsDevice, ContentManager content)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(content);
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _background = content.Load<Texture2D>("IndustrialBackground");
        _button = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ButtonWidth,
            ButtonHeight,
            false);
        _hoveredButton = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ButtonWidth,
            ButtonHeight,
            true);
    }

    /// <summary>Draws the dimmed industrial screen background.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="viewport">The complete game viewport.</param>
    internal void DrawBackground(SpriteBatch spriteBatch, Viewport viewport)
    {
        spriteBatch.Draw(
            _background,
            new Rectangle(0, 0, viewport.Width, viewport.Height),
            new Color(120, 130, 130));
        spriteBatch.Draw(
            _pixel,
            new Rectangle(0, 0, viewport.Width, viewport.Height),
            new Color(1, 8, 12, 188));
    }

    /// <summary>
    /// Draws one labeled editable text field, including selection and caret.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="label">The caption drawn above the field.</param>
    /// <param name="input">The edited text buffer.</param>
    /// <param name="bounds">The field bounds.</param>
    /// <param name="focused">Whether the field currently owns keyboard focus.</param>
    /// <param name="scale">The interface scale.</param>
    internal void DrawInput(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string label,
        TextInputBuffer input,
        Rectangle bounds,
        bool focused,
        float scale)
    {
        string value = input.Value;
        int caret = input.Caret;
        int selectionStart = input.SelectionStart;
        int selectionLength = input.SelectionLength;
        spriteBatch.Draw(
            _pixel,
            bounds,
            focused ? new Color(22, 56, 70, 245) : new Color(8, 23, 31, 240));
        IndustrialUiPrimitives.DrawBorder(
            spriteBatch,
            _pixel,
            bounds,
            Math.Max(1, (int)(2 * scale)),
            focused ? new Color(94, 181, 207) : new Color(48, 94, 111));
        spriteBatch.DrawString(
            font,
            GameText.Get(label),
            new Vector2(bounds.X, bounds.Y - 24 * scale),
            new Color(140, 183, 198),
            0,
            Vector2.Zero,
            0.34f * scale,
            SpriteEffects.None,
            0);
        int clampedSelectionStart = Math.Clamp(selectionStart, 0, value.Length);
        int clampedSelectionEnd = Math.Clamp(
            selectionStart + selectionLength,
            clampedSelectionStart,
            value.Length);
        float textScale = 0.50f * scale;
        if (focused && clampedSelectionEnd > clampedSelectionStart)
        {
            float selectionOffset = font.MeasureString(value[..clampedSelectionStart]).X * textScale;
            float selectionWidth = font
                .MeasureString(value[clampedSelectionStart..clampedSelectionEnd]).X * textScale;
            int selectionHeight = Math.Max(8, (int)(30 * scale));
            spriteBatch.Draw(
                _pixel,
                new Rectangle(
                    bounds.X + 18 + (int)selectionOffset,
                    bounds.Center.Y - selectionHeight / 2,
                    Math.Max(1, (int)MathF.Ceiling(selectionWidth)),
                    selectionHeight),
                new Color(48, 115, 141, 225));
        }

        DrawText(spriteBatch, font, value, bounds, textScale, new Color(205, 226, 233));
        if (!focused)
        {
            return;
        }

        int clampedCaret = Math.Clamp(caret, 0, value.Length);
        float caretOffset = font.MeasureString(value[..clampedCaret]).X * textScale;
        int caretHeight = Math.Max(8, (int)(26 * scale));
        var caretBounds = new Rectangle(
            bounds.X + 18 + (int)caretOffset,
            bounds.Center.Y - caretHeight / 2,
            Math.Max(1, (int)(2 * scale)),
            caretHeight);
        spriteBatch.Draw(_pixel, caretBounds, new Color(230, 239, 241));
    }

    /// <summary>Draws one industrial action button.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="label">The button label.</param>
    /// <param name="bounds">The button bounds.</param>
    /// <param name="hovered">Whether the mouse is over the button.</param>
    /// <param name="scale">The interface scale.</param>
    /// <param name="enabled">Whether the button can currently be used.</param>
    internal void DrawButton(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string label,
        Rectangle bounds,
        bool hovered,
        float scale,
        bool enabled = true)
    {
        Texture2D texture = enabled && hovered ? _hoveredButton : _button;
        spriteBatch.Draw(texture, bounds, enabled ? Color.White : new Color(95, 105, 108));
        label = GameText.Get(label);
        float textScale = 0.48f * scale;
        Vector2 size = font.MeasureString(label) * textScale;
        Color color = !enabled
            ? new Color(105, 120, 124)
            : hovered ? Color.White : new Color(197, 213, 218);
        spriteBatch.DrawString(
            font,
            label,
            new Vector2(bounds.Center.X - size.X / 2, bounds.Center.Y - size.Y / 2),
            color,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }

    /// <summary>Draws text vertically centered in a rectangular field.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="text">The text to draw.</param>
    /// <param name="bounds">The containing bounds.</param>
    /// <param name="scale">The text scale.</param>
    /// <param name="color">The text color.</param>
    internal static void DrawText(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string text,
        Rectangle bounds,
        float scale,
        Color color)
    {
        Vector2 size = font.MeasureString(text) * scale;
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(bounds.X + 18, bounds.Center.Y - size.Y / 2),
            color,
            0,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0);
    }

    /// <summary>Releases the generated button textures.</summary>
    public void Dispose()
    {
        _hoveredButton.Dispose();
        _button.Dispose();
    }
}
