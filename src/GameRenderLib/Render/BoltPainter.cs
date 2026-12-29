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

using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>
/// Draws the straight segments every procedural bolt is built from.
/// </summary>
/// <remarks>
/// Beam weapons and energy fences both draw a run of segments as five parallel lines: a white
/// core with two coloured fringes that give the effect its identity. Only the colours and the
/// polyline differ, so both renderers share this painter and its single line texture.
/// </remarks>
internal sealed class BoltPainter : IDisposable
{
    /// <summary>The number of parallel lines drawn to each side of the core.</summary>
    internal const int FringeCount = 2;

    private readonly Texture2D _line;

    /// <summary>
    /// Creates a painter with its own single-pixel line texture.
    /// </summary>
    /// <param name="graphicsDevice">The device the line texture is created on.</param>
    internal BoltPainter(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _line = new Texture2D(graphicsDevice, 1, 1);
        _line.SetData([Color.White]);
    }

    /// <summary>
    /// Draws one segment as a stack of parallel coloured lines.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="from">The segment start in screen coordinates.</param>
    /// <param name="to">The segment end in screen coordinates.</param>
    /// <param name="colors">The colours from the centre line outwards.</param>
    internal void DrawSegment(SpriteBatch spriteBatch, Vector2 from, Vector2 to, Color[] colors)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(colors);

        Vector2 delta = to - from;
        float length = delta.Length();
        if (length < float.Epsilon)
        {
            return;
        }

        float angle = MathF.Atan2(delta.Y, delta.X);
        var normal = new Vector2(-delta.Y / length, delta.X / length);

        for (int offset = -FringeCount; offset <= FringeCount; offset++)
        {
            Color color = colors[Math.Min(Math.Abs(offset), colors.Length - 1)];
            spriteBatch.Draw(
                _line,
                from + (normal * offset),
                null,
                color,
                angle,
                Vector2.Zero,
                new Vector2(length, 1f),
                SpriteEffects.None,
                0f);
        }
    }

    /// <summary>
    /// Determines whether one segment can be seen at all.
    /// </summary>
    /// <param name="from">The segment start in world coordinates.</param>
    /// <param name="to">The segment end in world coordinates.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <returns>Whether the segment's bounding box overlaps the visible area.</returns>
    internal static bool IsSegmentVisible(Vector2 from, Vector2 to, Rectangle visibleWorldArea)
    {
        int left = (int)MathF.Min(from.X, to.X) - FringeCount;
        int top = (int)MathF.Min(from.Y, to.Y) - FringeCount;
        int width = (int)MathF.Abs(to.X - from.X) + (FringeCount * 2) + 1;
        int height = (int)MathF.Abs(to.Y - from.Y) + (FringeCount * 2) + 1;
        return visibleWorldArea.Intersects(new Rectangle(left, top, width, height));
    }

    /// <summary>
    /// Releases the line texture.
    /// </summary>
    public void Dispose() => _line.Dispose();
}
