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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the flight animation selected by the shared projectile and shadow renderer.</summary>
public sealed class ProjectileAnimationTests
{
    /// <summary>Advances looping rocket frames while leaving single-frame projectiles unchanged.</summary>
    [Theory]
    [InlineData(1, new[] { 0, 0, 0, 0, 0, 0 })]
    [InlineData(2, new[] { 0, 0, 1, 0, 0, 1 })]
    [InlineData(4, new[] { 0, 0, 1, 2, 2, 3, 0, 0, 1, 2 })]
    public void FlightAgeAdvancesNativeAnimation(int frameCount, int[] expectedFrames)
    {
        GameSpriteAnimation animation = CreateAnimation(0, frameCount);
        GameSprite sprite = CreateSprite(animation);
        Projectile projectile = CreateProjectile();

        foreach (int expected in expectedFrames)
        {
            Assert.Same(animation.Frames[expected], Resolve(sprite, projectile));
            projectile.AdvanceTo(projectile.Position);
        }

        Assert.Equal(0, projectile.FrameIndex);
        Assert.Equal(-1, projectile.RawAnimationSelector);
    }

    /// <summary>Uses each animation's native timing and holds the last frame of a non-looping sequence.</summary>
    [Theory]
    [InlineData(true, new[] { 0, 1, 2, 0, 1, 2 })]
    [InlineData(false, new[] { 0, 1, 2, 3, 3, 3 })]
    public void NativeTimingAndTerminatorAreHonored(bool isLooping, int[] expectedFrames)
    {
        GameSpriteAnimation animation = CreateAnimation(0, 4, isLooping, timingMultiplier: 2);
        GameSprite sprite = CreateSprite(animation);
        Projectile projectile = CreateProjectile();

        foreach (int expected in expectedFrames)
        {
            Assert.Same(animation.Frames[expected], Resolve(sprite, projectile));
            projectile.AdvanceTo(projectile.Position);
        }
    }

    /// <summary>Starts a new shot at frame zero independently of older shots and the presentation clock.</summary>
    [Fact]
    public void NewShotsStartAtTheirOwnFirstFrame()
    {
        GameSpriteAnimation animation = CreateAnimation(0, 4);
        GameSprite sprite = CreateSprite(animation);
        Projectile older = CreateProjectile();
        for (int tick = 0; tick < 4; tick++)
        {
            older.AdvanceTo(older.Position);
        }

        Assert.Same(animation.Frames[2], Resolve(sprite, older));
        Assert.Same(animation.Frames[0], Resolve(sprite, CreateProjectile()));
        Assert.Same(animation.Frames[2], LegacyFrameSelection.GetFrame(
            sprite, 0, -1, 0, 0, older, "shadow", animationElapsedTime: null));
    }

    /// <summary>Changes to the weapon's new directional sequence without restarting its flight clock.</summary>
    [Fact]
    public void DirectionChangesRetainAnimationProgress()
    {
        WeaponDefinition weapon = WeaponCatalog.Get(7);
        GameSpriteAnimation north = CreateAnimation(weapon.GetFlightAnimationIndex(0), 2);
        GameSpriteAnimation east = CreateAnimation(weapon.GetFlightAnimationIndex(4), 2);
        GameSprite sprite = CreateSprite(north, east);
        Projectile projectile = CreateProjectile();
        projectile.AnimationIndex = north.Index;
        projectile.AdvanceTo(projectile.Position);
        projectile.AdvanceTo(projectile.Position);

        Assert.Same(north.Frames[1], Resolve(sprite, projectile));

        projectile.Direction = 4;
        projectile.AnimationIndex = weapon.GetFlightAnimationIndex(projectile.Direction);

        Assert.Same(east.Frames[1], Resolve(sprite, projectile));
        projectile.AdvanceTo(projectile.Position);
        projectile.AdvanceTo(projectile.Position);
        Assert.Same(east.Frames[0], Resolve(sprite, projectile));
    }

    /// <summary>Runs the renderer's frame selection with an unrelated presentation time.</summary>
    private static GameSpriteFrame Resolve(GameSprite sprite, Projectile projectile) =>
        LegacyFrameSelection.GetFrame(
            sprite, projectile.AnimationIndex, projectile.DirectionTableIndex,
            projectile.Direction, projectile.FrameIndex, projectile, "primary",
            TimeSpan.FromMilliseconds(37_150));

    /// <summary>Creates a rocket at the beginning of its flight.</summary>
    private static Projectile CreateProjectile() =>
        new(FixedVector2.Zero, 1, 102, 7, Guid.NewGuid(), Guid.Empty,
            FixedVector2.FromPixels(320, 0), new int[WeaponDefinition.DamageClassCount]);

    /// <summary>Creates a minimal palette-indexed sprite without requiring a graphics device.</summary>
    private static GameSprite CreateSprite(params GameSpriteAnimation[] animations) =>
        new(102, "Projectile", GameSpriteCategory.Other, GameSpriteFaction.None,
            animations, [], new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>());

    /// <summary>Creates a distinct sequence with the specified native timing and loop terminator.</summary>
    private static GameSpriteAnimation CreateAnimation(
        int index, int frameCount, bool isLooping = true, uint timingMultiplier = 1) =>
        new(index, sequenceOffset: 0,
            timingRaw: (EntityAnimationFrameResolver.MobdReferenceTimingValue * timingMultiplier) << 8,
            terminator: isLooping ? -1 : 0,
            Enumerable.Range(0, frameCount).Select(frame => new GameSpriteFrame(
                frame, new Rectangle(0, 0, 1, 1), 0, 0, [], [],
                GameSpritePaletteBinding.LpkDefault, ["test-palette"])));
}
