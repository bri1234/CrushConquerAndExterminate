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

using GameCoreLib.Entity;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>
/// Draws the bolts of beam weapons, which have no sprite of their own.
/// </summary>
/// <remarks>
/// The shared <see cref="BoltPainter"/> draws beams as straight segments. The fringe
/// colours distinguish an Arc Strider shot from a Lightning Generator discharge.
/// </remarks>
internal sealed class BeamEffectRenderer
{
    /// <summary>
    /// The colours of each beam style, from the centre line outwards.
    /// </summary>
    private static readonly Color[][] StyleColors =
    [
        [new Color(255, 255, 255), new Color(8, 255, 210), new Color(0, 198, 165)],   // Arc Strider
        [new Color(255, 255, 255), new Color(123, 198, 255), new Color(16, 115, 181)], // laser module
        [new Color(255, 255, 255), new Color(239, 123, 231), new Color(247, 25, 214)], // lightning generator
        [new Color(255, 255, 255), new Color(222, 189, 115), new Color(222, 132, 0)],  // breath of death
    ];

    private readonly BoltPainter _painter;

    /// <summary>
    /// Creates a beam renderer drawing through a shared painter.
    /// </summary>
    /// <param name="painter">The painter drawing the individual segments.</param>
    internal BeamEffectRenderer(BoltPainter painter)
    {
        ArgumentNullException.ThrowIfNull(painter);
        _painter = painter;
    }

    /// <summary>
    /// Draws every visible bolt of one level.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="beams">The bolts currently standing.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        IEnumerable<BeamEffectEntity> beams,
        Rectangle visibleWorldArea)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(beams);

        var cameraOffset = new Vector2(visibleWorldArea.X, visibleWorldArea.Y);
        foreach (BeamEffectEntity beam in beams)
        {
            Color[] colors = StyleColors[beam.Style];
            Vector2 previous = beam.Position.ToVector2();
            foreach (FixedVector2 node in beam.Nodes)
            {
                Vector2 current = node.ToVector2();
                if (BoltPainter.IsSegmentVisible(previous, current, visibleWorldArea))
                {
                    _painter.DrawSegment(
                        spriteBatch,
                        previous - cameraOffset,
                        current - cameraOffset,
                        colors);
                }

                previous = current;
            }
        }
    }
}
