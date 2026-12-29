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
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>
/// Provides the small drawing and reference-canvas operations shared by industrial screens.
/// </summary>
internal static class IndustrialUiPrimitives
{
    /// <summary>
    /// The height of the interface reference canvas that all screens are laid out on.
    /// </summary>
    internal const int ReferenceCanvasHeight = 720;

    /// <summary>
    /// The width of the interface reference canvas that all screens are laid out on.
    /// </summary>
    internal const int ReferenceCanvasWidth = 1280;

    /// <summary>
    /// Gets the top edge of the vertically centered interface reference canvas.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The Y coordinate of the canvas top edge in screen pixels.</returns>
    internal static int GetCanvasTop(UiMetrics metrics) =>
        (metrics.Viewport.Height - (int)(ReferenceCanvasHeight * metrics.Scale)) / 2;

    /// <summary>
    /// Gets the left edge of the horizontally centered interface reference canvas.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The X coordinate of the canvas left edge in screen pixels.</returns>
    internal static int GetCanvasLeft(UiMetrics metrics) =>
        (metrics.Viewport.Width - (int)(ReferenceCanvasWidth * metrics.Scale)) / 2;

    /// <summary>
    /// Draws a solid border inside a rectangle.
    /// </summary>
    internal static void DrawBorder(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        Rectangle bounds,
        int thickness,
        Color color)
    {
        spriteBatch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, bounds.Width, thickness), color);
        spriteBatch.Draw(pixel, new Rectangle(bounds.X, bounds.Bottom - thickness, bounds.Width, thickness), color);
        spriteBatch.Draw(pixel, new Rectangle(bounds.X, bounds.Y, thickness, bounds.Height), color);
        spriteBatch.Draw(pixel, new Rectangle(bounds.Right - thickness, bounds.Y, thickness, bounds.Height), color);
    }

    /// <summary>
    /// Draws text centered horizontally within a rectangle.
    /// </summary>
    internal static void DrawCenteredText(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string text,
        Rectangle bounds,
        float y,
        float scale,
        Color color)
    {
        text = GameText.Get(text);
        Vector2 size = font.MeasureString(text) * scale;
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(bounds.Center.X - size.X / 2, y),
            color,
            0,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0);
    }

    /// <summary>
    /// Draws text horizontally centered in the viewport at a reference canvas Y coordinate.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The font used for the text.</param>
    /// <param name="text">The text to draw.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="referenceY">The unscaled Y coordinate on the reference canvas.</param>
    /// <param name="textScale">The unscaled text size factor.</param>
    /// <param name="color">The text color.</param>
    internal static void DrawCanvasCenteredText(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string text,
        UiMetrics metrics,
        float referenceY,
        float textScale,
        Color color)
    {
        float scale = textScale * metrics.Scale;
        text = GameText.Get(text);
        Vector2 size = font.MeasureString(text) * scale;
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(
                (metrics.Viewport.Width - size.X) / 2,
                GetCanvasTop(metrics) + referenceY * metrics.Scale),
            color,
            0,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0);
    }

    /// <summary>
    /// Fills a rectangle and draws the industrial double border around it.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="pixel">The shared white pixel texture.</param>
    /// <param name="bounds">The panel bounds.</param>
    /// <param name="fill">The panel background color.</param>
    /// <param name="outerBorder">The bright outer border color.</param>
    /// <param name="innerBorder">The dim inner border color.</param>
    /// <param name="outerThickness">The outer border thickness in screen pixels.</param>
    /// <param name="innerThickness">The inner border thickness in screen pixels.</param>
    /// <param name="innerInset">The inset of the inner border in screen pixels.</param>
    /// <returns>The bounds enclosed by the inner border.</returns>
    internal static Rectangle DrawPanel(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        Rectangle bounds,
        Color fill,
        Color outerBorder,
        Color innerBorder,
        int outerThickness,
        int innerThickness,
        int innerInset)
    {
        spriteBatch.Draw(pixel, bounds, fill);
        DrawBorder(spriteBatch, pixel, bounds, outerThickness, outerBorder);
        Rectangle inner = Inflate(bounds, -innerInset);
        DrawBorder(spriteBatch, pixel, inner, innerThickness, innerBorder);
        return inner;
    }

    /// <summary>
    /// Grows or shrinks a rectangle on all four sides.
    /// </summary>
    /// <param name="bounds">The rectangle to change.</param>
    /// <param name="amount">The positive or negative amount applied to every side.</param>
    /// <returns>The changed rectangle.</returns>
    internal static Rectangle Inflate(Rectangle bounds, int amount) => new(
        bounds.X - amount,
        bounds.Y - amount,
        bounds.Width + 2 * amount,
        bounds.Height + 2 * amount);

    /// <summary>
    /// Scales a reference rectangle into a centered interface canvas.
    /// </summary>
    internal static Rectangle ScaleRectangle(
        UiMetrics metrics,
        Rectangle rectangle,
        int referenceWidth = ReferenceCanvasWidth,
        int referenceHeight = ReferenceCanvasHeight)
    {
        GameDisplayScale.Validate(metrics.Scale);
        int left = (metrics.Viewport.Width - (int)(referenceWidth * metrics.Scale)) / 2;
        int top = (metrics.Viewport.Height - (int)(referenceHeight * metrics.Scale)) / 2;
        return new Rectangle(
            left + (int)(rectangle.X * metrics.Scale),
            top + (int)(rectangle.Y * metrics.Scale),
            (int)(rectangle.Width * metrics.Scale),
            (int)(rectangle.Height * metrics.Scale));
    }
}
