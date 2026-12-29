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

using GameApp.GameScreen;
using GameApp.Sidebar;
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Draws the message feed and the open message line above the match.
/// </summary>
internal static class MatchMessagesRenderer
{
    private const float TextScale = 0.5f;
    private static readonly Color BackgroundColor = new(2, 8, 9, 220);
    private static readonly Color TextColor = new(158, 214, 190);
    private static readonly Color SelectionColor = new(60, 110, 92);

    /// <summary>
    /// Draws the current feed lines below the resource counter.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch, which is not yet begun.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="feed">The lines to draw.</param>
    internal static void DrawFeed(
        SpriteBatch spriteBatch,
        SpriteFont font,
        UiMetrics metrics,
        MatchMessageFeed feed)
    {
        ArgumentNullException.ThrowIfNull(feed);
        if (!feed.Lines.Any())
        {
            return;
        }

        float scale = TextScale * metrics.Scale;
        int padding = metrics.ScalePixels(4);
        Texture2D pixel = IndustrialUiTextures.GetWhitePixel(spriteBatch.GraphicsDevice);
        Rectangle resources = GameResourceCounterRenderer.GetBounds(metrics);
        int y = resources.Bottom + padding;

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        foreach (string line in feed.Lines)
        {
            Vector2 size = font.MeasureString(line) * scale;
            var bounds = new Rectangle(
                resources.X,
                y,
                (int)Math.Ceiling(size.X) + padding * 2,
                (int)Math.Ceiling(size.Y) + padding);
            spriteBatch.Draw(pixel, bounds, BackgroundColor);
            spriteBatch.DrawString(
                font,
                line,
                new Vector2(bounds.X + padding, bounds.Y + padding / 2f),
                TextColor,
                0,
                Vector2.Zero,
                scale,
                SpriteEffects.None,
                0);
            y = bounds.Bottom + padding / 2;
        }

        spriteBatch.End();
    }

    /// <summary>
    /// Draws the message line left of its sidebar button.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch, which is not yet begun.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="input">The text being typed.</param>
    internal static void DrawInput(
        SpriteBatch spriteBatch,
        SpriteFont font,
        UiMetrics metrics,
        TextInputBuffer input)
    {
        ArgumentNullException.ThrowIfNull(input);
        float scale = TextScale * metrics.Scale;
        int padding = metrics.ScalePixels(6);
        Texture2D pixel = IndustrialUiTextures.GetWhitePixel(spriteBatch.GraphicsDevice);
        Rectangle bounds = GameSidebarLayout.GetMessageInputBounds(metrics);
        float lineHeight = font.LineSpacing * scale;
        float textY = bounds.Center.Y - lineHeight / 2f;
        float textX = bounds.X + padding;

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(pixel, bounds, BackgroundColor);
        if (input.HasSelection)
        {
            float selectionX = textX + font.MeasureString(input.Value[..input.SelectionStart]).X * scale;
            float selectionWidth = font.MeasureString(input.SelectedText).X * scale;
            spriteBatch.Draw(
                pixel,
                new Rectangle((int)selectionX, (int)textY, (int)Math.Ceiling(selectionWidth), (int)lineHeight),
                SelectionColor);
        }

        spriteBatch.DrawString(
            font,
            input.Value,
            new Vector2(textX, textY),
            TextColor,
            0,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0);
        float caretX = textX + font.MeasureString(input.Value[..input.Caret]).X * scale;
        spriteBatch.Draw(
            pixel,
            new Rectangle((int)caretX, (int)textY, Math.Max(1, metrics.ScalePixels(1)), (int)lineHeight),
            TextColor);
        spriteBatch.End();
    }
}
