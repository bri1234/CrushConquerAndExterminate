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
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the frame the renderer draws for an opened tech bunker.</summary>
public sealed class TechBunkerRenderingTests
{
    /// <summary>
    /// An opened bunker shows the last frame of its opening animation, although the simulation marks it with an
    /// animation that the bunker sprite of the multiplayer maps (closed, opening, blinking) does not have.
    /// </summary>
    [Fact]
    public void OpenedBunkerShowsTheEndOfItsOpeningAnimation()
    {
        GameSpriteAnimation closed = CreateAnimation(0, 1);
        GameSpriteAnimation opening = CreateAnimation(1, 24);
        GameSpriteAnimation blinking = CreateAnimation(2, 3);
        GameSprite sprite = new(252, "Tech bunker", GameSpriteCategory.Building, GameSpriteFaction.None,
            [closed, opening, blinking], [], new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>());
        var bunker = new TechBunker(FixedVector2.Zero, 0, 252);

        bunker.Open(1);

        Assert.DoesNotContain(sprite.Animations, animation => animation.Index == bunker.AnimationIndex);
        Assert.Same(opening.Frames[^1], LegacyFrameSelection.GetOpenedTechBunkerFrame(sprite, bunker));
    }

    /// <summary>Creates an animation of distinct one-pixel frames.</summary>
    private static GameSpriteAnimation CreateAnimation(int index, int frameCount) =>
        new(index, sequenceOffset: 0, timingRaw: 0, terminator: -1,
            Enumerable.Range(0, frameCount).Select(frame => new GameSpriteFrame(
                frame, new Rectangle(0, 0, 1, 1), 0, 0, [], [],
                GameSpritePaletteBinding.LpkDefault, ["test-palette"])));
}
