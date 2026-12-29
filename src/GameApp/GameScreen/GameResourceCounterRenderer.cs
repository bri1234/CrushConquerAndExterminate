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
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.GameScreen;

/// <summary>
/// Draws the local player's resource counter at the top center of the game viewport.
/// </summary>
internal static class GameResourceCounterRenderer
{
    private const int ReferenceWidth = 92;
    private const int ReferenceHeight = 28;
    private const int ReferenceBorderThickness = 2;
    private static readonly Color CounterAccentColor = new(184, 207, 219);

    /// <summary>
    /// Gets the screen-space bounds of the resource counter.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The top-centered counter bounds.</returns>
    internal static Rectangle GetBounds(UiMetrics metrics)
    {
        int width = metrics.ScalePixels(ReferenceWidth);
        int height = metrics.ScalePixels(ReferenceHeight);
        return new Rectangle(
            metrics.Viewport.X + (metrics.Viewport.Width - width) / 2,
            metrics.Viewport.Y,
            width,
            height);
    }

    /// <summary>
    /// Creates the text displayed inside the resource counter.
    /// </summary>
    /// <param name="resources">The player's non-negative resource amount.</param>
    /// <returns>The current resource amount.</returns>
    internal static string GetDisplayText(int resources)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(resources);
        return resources.ToString();
    }

    /// <summary>
    /// Draws the resource counter for one player.
    /// </summary>
    /// <param name="spriteBatch">The active screen-space sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="pixel">The one-pixel texture used for the panel.</param>
    /// <param name="resources">The player's current resource amount.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal static void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        int resources,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(pixel);

        Rectangle bounds = GetBounds(metrics);
        int borderThickness = metrics.ScalePixels(ReferenceBorderThickness);
        spriteBatch.Draw(pixel, bounds, new Color(8, 14, 12, 235));
        IndustrialUiPrimitives.DrawBorder(
            spriteBatch,
            pixel,
            bounds,
            borderThickness,
            CounterAccentColor);

        string text = GetDisplayText(resources);
        float textScale = metrics.Scale;
        Vector2 textSize = font.MeasureString(text) * textScale;
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(
                bounds.Center.X - textSize.X / 2,
                bounds.Center.Y - textSize.Y / 2),
            CounterAccentColor,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }
}
