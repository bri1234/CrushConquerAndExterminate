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

using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameApp.Audio;

/// <summary>
/// Calculates simple camera-relative attenuation and stereo pan for world sounds.
/// </summary>
internal static class GameSoundSpatializer
{
    /// <summary>
    /// Calculates a full-volume mix inside the viewport and a linear fade over one
    /// additional viewport extent outside it.
    /// </summary>
    /// <param name="worldPosition">The sound position in world pixels.</param>
    /// <param name="visibleWorldArea">The world area currently shown by the map viewport.</param>
    /// <returns>The normalized playback mix.</returns>
    internal static GameSoundMix Calculate(
        FixedVector2 worldPosition,
        Rectangle visibleWorldArea)
    {
        if (visibleWorldArea.Width <= 0 || visibleWorldArea.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(visibleWorldArea));
        }

        Vector2 position = worldPosition.ToVector2();
        float halfWidth = visibleWorldArea.Width / 2f;
        float halfHeight = visibleWorldArea.Height / 2f;
        float normalizedX = (position.X - visibleWorldArea.Center.X) / halfWidth;
        float normalizedY = (position.Y - visibleWorldArea.Center.Y) / halfHeight;
        float outsideDistance = MathF.Max(
            MathF.Max(MathF.Abs(normalizedX), MathF.Abs(normalizedY)) - 1f,
            0f);
        return new GameSoundMix(
            Math.Clamp(1f - outsideDistance, 0f, 1f),
            Math.Clamp(normalizedX, -1f, 1f));
    }
}
