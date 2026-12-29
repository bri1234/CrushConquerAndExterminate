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

namespace GameApp.UI;

/// <summary>
/// Provides calculations for DPI-scaled screen geometry.
/// </summary>
internal static class GameDisplayScale
{
    /// <summary>
    /// Scales a logical pixel length by an explicit display scale.
    /// </summary>
    /// <param name="logicalPixels">The positive logical-pixel length.</param>
    /// <param name="displayScale">The positive DPI scale.</param>
    /// <returns>The scaled whole-pixel length.</returns>
    internal static int ScalePixels(int logicalPixels, float displayScale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(logicalPixels);
        Validate(displayScale);
        return Math.Max(1, (int)MathF.Round(logicalPixels * displayScale));
    }

    /// <summary>
    /// Validates a display scale before it is used for layout or rendering.
    /// </summary>
    /// <param name="displayScale">The display scale to validate.</param>
    internal static void Validate(float displayScale)
    {
        if (!float.IsFinite(displayScale) || displayScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(displayScale));
        }
    }
}
