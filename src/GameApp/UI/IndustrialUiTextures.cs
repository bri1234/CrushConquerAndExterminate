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

using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>
/// Provides the solid-color textures shared by all industrial renderers.
/// The cached textures belong to their graphics device and must not be disposed by callers.
/// </summary>
internal static class IndustrialUiTextures
{
    private static readonly ConditionalWeakTable<GraphicsDevice, Texture2D> WhitePixels = new();

    /// <summary>
    /// Gets the shared opaque one-by-one white pixel of a graphics device.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device that owns the texture.</param>
    /// <returns>The cached white pixel used for rectangles, borders, and bars.</returns>
    internal static Texture2D GetWhitePixel(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        if (WhitePixels.TryGetValue(graphicsDevice, out Texture2D? cached))
        {
            if (!cached.IsDisposed)
            {
                return cached;
            }

            WhitePixels.Remove(graphicsDevice);
        }

        var pixel = new Texture2D(graphicsDevice, 1, 1);
        pixel.SetData([Color.White]);
        WhitePixels.Add(graphicsDevice, pixel);
        return pixel;
    }
}
