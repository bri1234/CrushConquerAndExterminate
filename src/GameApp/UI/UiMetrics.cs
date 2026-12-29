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

namespace GameApp.UI;

/// <summary>
/// The screen area and interface scale everything on one frame is laid out against.
/// </summary>
/// <param name="Viewport">The area the frame is drawn into.</param>
/// <param name="Scale">The DPI scale every measurement is multiplied by.</param>
/// <remarks>
/// Neither half means anything without the other: a rectangle laid out for the wrong scale is
/// as wrong as one laid out for the wrong window. The two were passed side by side through
/// every layout, hit test, and renderer in the application, which is a pair asking to be named.
/// Naming it also removes the one mistake the old signatures allowed - handing the scale to one
/// call and forgetting it in the next, with nothing able to notice the difference.
/// </remarks>
internal readonly record struct UiMetrics(Viewport Viewport, float Scale)
{
    /// <summary>Fits the full menu canvas into a small window without enlarging controls above monitor DPI.</summary>
    internal UiMetrics FitMenu()
    {
        if (Viewport.Width <= 0 || Viewport.Height <= 0) return this;

        float widthScale = (float)Viewport.Width / IndustrialUiPrimitives.ReferenceCanvasWidth;
        float heightScale = (float)Viewport.Height / IndustrialUiPrimitives.ReferenceCanvasHeight;
        return new UiMetrics(Viewport, Math.Min(Scale, Math.Min(widthScale, heightScale)));
    }

    /// <summary>
    /// Scales a logical pixel length to this frame.
    /// </summary>
    /// <param name="logicalPixels">The positive logical-pixel length.</param>
    /// <returns>The scaled whole-pixel length.</returns>
    /// <remarks>
    /// Layout code reaches for this on almost every line, and naming the scale again at each
    /// of those places said nothing that the metrics did not already carry.
    /// </remarks>
    internal int ScalePixels(int logicalPixels) =>
        GameDisplayScale.ScalePixels(logicalPixels, Scale);
}
