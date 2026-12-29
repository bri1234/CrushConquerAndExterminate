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
/// Creates deterministic industrial button textures without external artwork.
/// </summary>
internal static class IndustrialTextureFactory
{
    /// <summary>
    /// Creates a chamfered, layered metal button texture.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create the texture.</param>
    /// <param name="width">The texture width.</param>
    /// <param name="height">The texture height.</param>
    /// <param name="hovered">Whether to generate the highlighted state.</param>
    /// <returns>The generated button texture.</returns>
    public static Texture2D CreateButton(GraphicsDevice graphicsDevice, int width, int height, bool hovered)
    {
        var pixels = new Color[width * height];
        var random = new Random(hovered ? 2141 : 2140);

        for (int y = 0; y < height; y++)
        {
            int chamfer = Math.Max(0, 10 - Math.Min(y, height - 1 - y));
            for (int x = chamfer; x < width - chamfer; x++)
            {
                int edgeDistance = Math.Min(
                    Math.Min(x - chamfer, width - chamfer - 1 - x),
                    Math.Min(y, height - 1 - y));
                Color color;
                if (edgeDistance < 2)
                {
                    color = hovered ? new Color(99, 165, 199) : new Color(49, 79, 99);
                }
                else if (edgeDistance < 5)
                {
                    color = y < height / 2 ? new Color(116, 137, 148) : new Color(27, 38, 47);
                }
                else
                {
                    int grain = random.Next(-5, 6);
                    int glow = hovered ? 16 : 0;
                    int ridge = y is > 10 and < 14 ? 11 : 0;
                    color = OpaqueColor(
                        23 + grain + glow / 3 + ridge / 2,
                        36 + grain + glow / 2 + ridge,
                        46 + grain + glow + ridge);
                }

                pixels[y * width + x] = color;
            }
        }

        DrawButtonDetails(pixels, width, height, hovered);
        var texture = new Texture2D(graphicsDevice, width, height);
        texture.SetData(pixels);
        return texture;
    }

    /// <summary>
    /// Adds rails and glowing fasteners to a generated button.
    /// </summary>
    /// <param name="pixels">The target pixel buffer.</param>
    /// <param name="width">The buffer width.</param>
    /// <param name="height">The buffer height.</param>
    /// <param name="hovered">Whether the button is highlighted.</param>
    private static void DrawButtonDetails(Color[] pixels, int width, int height, bool hovered)
    {
        FillRectangle(pixels, width, height, 23, 10, width - 46, 2, new Color(103, 131, 145));
        FillRectangle(pixels, width, height, 23, height - 12, width - 46, 2, new Color(9, 18, 24));
        Color lamp = hovered ? new Color(116, 207, 238) : new Color(43, 111, 143);

        foreach (int x in new[] { 14, width - 15 })
        {
            DrawDisc(pixels, width, height, x, height / 2, 6, new Color(11, 18, 23));
            DrawDisc(pixels, width, height, x - 1, height / 2 - 1, 3, lamp);
            if (hovered)
            {
                SetPixel(pixels, width, height, x - 2, height / 2 - 2, new Color(220, 247, 255));
            }
        }
    }

    /// <summary>
    /// Draws a filled circle into the target buffer.
    /// </summary>
    /// <param name="pixels">The target pixel buffer.</param>
    /// <param name="width">The buffer width.</param>
    /// <param name="height">The buffer height.</param>
    /// <param name="centerX">The circle center X coordinate.</param>
    /// <param name="centerY">The circle center Y coordinate.</param>
    /// <param name="radius">The circle radius.</param>
    /// <param name="color">The fill color.</param>
    private static void DrawDisc(
        Color[] pixels,
        int width,
        int height,
        int centerX,
        int centerY,
        int radius,
        Color color)
    {
        int radiusSquared = radius * radius;
        for (int y = -radius; y <= radius; y++)
        {
            for (int x = -radius; x <= radius; x++)
            {
                if (x * x + y * y <= radiusSquared)
                {
                    SetPixel(pixels, width, height, centerX + x, centerY + y, color);
                }
            }
        }
    }

    /// <summary>
    /// Fills a clipped rectangle in the target buffer.
    /// </summary>
    /// <param name="pixels">The target pixel buffer.</param>
    /// <param name="bufferWidth">The buffer width.</param>
    /// <param name="bufferHeight">The buffer height.</param>
    /// <param name="x">The rectangle X coordinate.</param>
    /// <param name="y">The rectangle Y coordinate.</param>
    /// <param name="width">The rectangle width.</param>
    /// <param name="height">The rectangle height.</param>
    /// <param name="color">The fill color.</param>
    private static void FillRectangle(
        Color[] pixels,
        int bufferWidth,
        int bufferHeight,
        int x,
        int y,
        int width,
        int height,
        Color color)
    {
        int left = Math.Max(0, x);
        int top = Math.Max(0, y);
        int right = Math.Min(bufferWidth, x + width);
        int bottom = Math.Min(bufferHeight, y + height);
        for (int row = top; row < bottom; row++)
        {
            for (int column = left; column < right; column++)
            {
                pixels[row * bufferWidth + column] = color;
            }
        }
    }

    /// <summary>
    /// Sets one pixel when its coordinates are within the buffer.
    /// </summary>
    /// <param name="pixels">The target pixel buffer.</param>
    /// <param name="width">The buffer width.</param>
    /// <param name="height">The buffer height.</param>
    /// <param name="x">The pixel X coordinate.</param>
    /// <param name="y">The pixel Y coordinate.</param>
    /// <param name="color">The pixel color.</param>
    private static void SetPixel(Color[] pixels, int width, int height, int x, int y, Color color)
    {
        if (x >= 0 && x < width && y >= 0 && y < height)
        {
            pixels[y * width + x] = color;
        }
    }

    /// <summary>
    /// Creates an opaque color while clamping channel values.
    /// </summary>
    /// <param name="red">The red channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <returns>The clamped opaque color.</returns>
    private static Color OpaqueColor(int red, int green, int blue)
    {
        return new Color(Math.Clamp(red, 0, 255), Math.Clamp(green, 0, 255), Math.Clamp(blue, 0, 255));
    }
}
