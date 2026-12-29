/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Effects;

/// <summary>Provides the playback metadata of the explosion, debris, smoke and fire animations.</summary>
internal static class EffectAnimationTable
{
    /// <summary>Timing value for animations with the standard frame rate.</summary>
    private const uint StandardTimingValue = GameSpriteAnimationTiming.ReferenceTimingValue;

    /// <summary>The timing value shared by the explosions and the heavy organic debris.</summary>
    private const uint FastTimingValue = 0x2AAAAA;

    /// <summary>The timing value of the slower half of the smoke and fire pairs.</summary>
    private const uint SlowTimingValue = 0x1AAAAA;

    private static readonly (int FrameCount, uint TimingValue)[] ExplosionAnimations =
    [
        (26, FastTimingValue),
        (19, FastTimingValue),
        (23, FastTimingValue),
        (18, FastTimingValue),
        (20, FastTimingValue),
        (15, FastTimingValue),
        (18, FastTimingValue),
    ];

    private static readonly (int FrameCount, uint TimingValue)[] DebrisAnimations =
    [
        (15, StandardTimingValue),
        (15, StandardTimingValue),
        (13, StandardTimingValue),
        (13, StandardTimingValue),
        (12, StandardTimingValue),
        (12, StandardTimingValue),
        (12, StandardTimingValue),
        (12, StandardTimingValue),
        (15, StandardTimingValue),
        (10, StandardTimingValue),
        (10, StandardTimingValue),
        (10, StandardTimingValue),
        (10, StandardTimingValue),
        (10, StandardTimingValue),
        (10, StandardTimingValue),
        (8, SlowTimingValue),
        (8, StandardTimingValue),
        (8, SlowTimingValue),
        (8, StandardTimingValue),
        (8, SlowTimingValue),
        (8, StandardTimingValue),
        (8, StandardTimingValue),
        (8, StandardTimingValue),
        (20, FastTimingValue),
        (20, FastTimingValue),
        (17, FastTimingValue),
        (17, FastTimingValue),
        (17, FastTimingValue),
        (17, FastTimingValue),
    ];

    /// <summary>Gets the playback metadata of one destruction effect animation.</summary>
    /// <param name="spriteId">The explosion or debris sprite identifier.</param>
    /// <param name="animationIndex">The direct animation index within that sprite.</param>
    /// <returns>The frame count and decoded MOBD timing value.</returns>
    internal static (int FrameCount, uint TimingValue) Get(int spriteId, int animationIndex)
    {
        (int FrameCount, uint TimingValue)[] animations = spriteId switch
        {
            EffectFactory.ExplosionSpriteId => ExplosionAnimations,
            EffectFactory.DebrisSpriteId => DebrisAnimations,
            _ => throw new ArgumentOutOfRangeException(
                nameof(spriteId),
                $"Sprite {spriteId} carries no destruction effect animations."),
        };

        return (uint)animationIndex < (uint)animations.Length
            ? animations[animationIndex]
            : throw new ArgumentOutOfRangeException(
                nameof(animationIndex),
                $"Sprite {spriteId} contains no destruction animation {animationIndex}.");
    }
}
