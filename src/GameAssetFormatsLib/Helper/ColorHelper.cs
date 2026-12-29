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

namespace GameAssetFormatsLib.Helper;

/// <summary>
/// Provides helper methods for converting and comparing colors.
/// </summary>
public static class ColorHelper
{
    /// <summary>
    /// Converts a 15-bit RGB555 color to <c>0x00RRGGBB</c>.
    /// </summary>
    /// <param name="value">The RGB555 color.</param>
    /// <returns>The converted 24-bit RGB color.</returns>
    public static uint Rgb555ToRgb24(ushort value)
    {
        int red5 = (value >> 10) & 0x1F;
        int green5 = (value >> 5) & 0x1F;
        int blue5 = value & 0x1F;

        uint red8 = (uint)Math.Round(red5 * 255.0 / 31.0);
        uint green8 = (uint)Math.Round(green5 * 255.0 / 31.0);
        uint blue8 = (uint)Math.Round(blue5 * 255.0 / 31.0);

        return (red8 << 16) | (green8 << 8) | blue8;
    }

    /// <summary>
    /// Converts RGB555 to <c>0x00RRGGBB</c> by shifting each channel without rescaling it.
    /// </summary>
    /// <param name="value">The RGB555 color.</param>
    /// <returns>The converted 24-bit RGB color with channel values from 0 through 248.</returns>
    public static uint Rgb555ToRgb24Shifted(ushort value)
    {
        uint red = (uint)((value & 0x7C00) >> 7);
        uint green = (uint)((value & 0x03E0) >> 2);
        uint blue = (uint)((value & 0x001F) << 3);
        return (red << 16) | (green << 8) | blue;
    }

    /// <summary>
    /// Converts <c>0x00RRGGBB</c> to RGB555 by keeping the upper five bits of each channel.
    /// </summary>
    /// <param name="value">The 24-bit RGB color.</param>
    /// <returns>The converted RGB555 color.</returns>
    public static ushort Rgb24ToRgb555Shifted(uint value)
    {
        uint red = (value >> 16) & 0xFF;
        uint green = (value >> 8) & 0xFF;
        uint blue = value & 0xFF;
        return (ushort)(((red << 7) & 0x7C00) | ((green << 2) & 0x03E0) | ((blue >> 3) & 0x001F));
    }

    /// <summary>
    /// Exchanges the red and blue channels of a 24-bit color.
    /// </summary>
    /// <param name="value">The color in <c>0x00RRGGBB</c> format.</param>
    /// <returns>The color in <c>0x00BBGGRR</c> format.</returns>
    public static uint Rgb24ToBgr24(uint value)
    {
        return ((value & 0xFF) << 16) | (value & 0xFF00) | ((value & 0xFF0000) >> 16);
    }

    /// <summary>
    /// Calculates the squared Euclidean distance between two RGB colors.
    /// </summary>
    /// <param name="left">The first color in <c>0x00RRGGBB</c> format.</param>
    /// <param name="right">The second color in <c>0x00RRGGBB</c> format.</param>
    /// <returns>The squared distance between the colors.</returns>
    public static int RgbDistanceSquared(uint left, uint right)
    {
        int redDifference = (int)((left >> 16) & 0xFF) - (int)((right >> 16) & 0xFF);
        int greenDifference = (int)((left >> 8) & 0xFF) - (int)((right >> 8) & 0xFF);
        int blueDifference = (int)(left & 0xFF) - (int)(right & 0xFF);

        return redDifference * redDifference + greenDifference * greenDifference + blueDifference * blueDifference;
    }
}
