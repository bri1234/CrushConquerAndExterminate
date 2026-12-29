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

using GameApp.Audio;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies camera-relative sound attenuation and stereo pan.
/// </summary>
public sealed class GameSoundSpatializerTests
{
    /// <summary>
    /// Keeps sounds inside the visible map area at full volume while panning horizontally.
    /// </summary>
    [Fact]
    public void VisibleSoundsRemainAtFullVolume()
    {
        var visibleArea = new Rectangle(100, 200, 400, 200);

        GameSoundMix center = GameSoundSpatializer.Calculate(
            FixedVector2.FromPixels(300, 300),
            visibleArea);
        GameSoundMix right = GameSoundSpatializer.Calculate(
            FixedVector2.FromPixels(500, 300),
            visibleArea);

        Assert.Equal(1f, center.Volume);
        Assert.Equal(0f, center.Pan);
        Assert.Equal(1f, right.Volume);
        Assert.Equal(1f, right.Pan);
    }

    /// <summary>
    /// Fades sounds linearly to silence over one additional viewport extent.
    /// </summary>
    [Fact]
    public void OffscreenSoundsFadeToSilence()
    {
        var visibleArea = new Rectangle(0, 0, 100, 100);

        GameSoundMix halfway = GameSoundSpatializer.Calculate(
            FixedVector2.FromPixels(125, 50),
            visibleArea);
        GameSoundMix silent = GameSoundSpatializer.Calculate(
            FixedVector2.FromPixels(150, 50),
            visibleArea);

        Assert.Equal(0.5f, halfway.Volume, precision: 3);
        Assert.Equal(1f, halfway.Pan);
        Assert.Equal(0f, silent.Volume);
    }
}
