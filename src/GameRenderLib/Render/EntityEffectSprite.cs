/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;

namespace GameCoreLib.Render;

/// <summary>One looping effect sprite an entity carries at a fixed point of itself.</summary>
/// <remarks>
/// The smoke and fire of a damaged structure and the flame of a burning oil source are all of
/// this shape: a sprite that sits still, loops, and lives as long as the state that caused it.
/// </remarks>
internal sealed class EntityEffectSprite
{
    /// <summary>Creates one resolved effect sprite.</summary>
    /// <param name="owner">The entity the effect belongs to.</param>
    /// <param name="spriteId">The effect sprite the animation is drawn from.</param>
    /// <param name="animationIndex">The looping animation the effect plays.</param>
    /// <param name="worldPosition">The point of the owner the effect sits on.</param>
    /// <param name="heightInPixels">The height the effect is drawn above that point, which may be negative.</param>
    /// <param name="frameIndex">The animation frame the effect currently shows.</param>
    internal EntityEffectSprite(
        GameEntity owner,
        int spriteId,
        int animationIndex,
        Vector2 worldPosition,
        int heightInPixels,
        int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        ArgumentOutOfRangeException.ThrowIfNegative(animationIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        Owner = owner;
        SpriteId = spriteId;
        AnimationIndex = animationIndex;
        WorldPosition = worldPosition;
        HeightInPixels = heightInPixels;
        FrameIndex = frameIndex;
    }

    /// <summary>Creates one endlessly looping effect sprite at its current frame.</summary>
    /// <param name="owner">The entity the effect belongs to.</param>
    /// <param name="spriteId">The effect sprite the animation is drawn from.</param>
    /// <param name="animationIndex">The looping animation the effect plays.</param>
    /// <param name="worldPosition">The point of the owner the effect sits on.</param>
    /// <param name="heightInPixels">The height the effect is drawn above that point.</param>
    /// <param name="phase">The stream drawing the frame the animation starts on.</param>
    /// <param name="elapsedTime">The monotonic presentation time.</param>
    /// <returns>The resolved effect sprite.</returns>
    internal static EntityEffectSprite CreateLooping(
        GameEntity owner,
        int spriteId,
        int animationIndex,
        Vector2 worldPosition,
        int heightInPixels,
        ref DeterministicRandom phase,
        TimeSpan elapsedTime)
    {
        (int frameCount, uint timingValue) = EffectAnimationTable.Get(spriteId, animationIndex);
        double framesPerSecond = GameSpriteAnimationTiming.GetFramesPerSecond(timingValue);
        long playedFrameCount = (long)(elapsedTime.TotalSeconds * framesPerSecond);
        return new EntityEffectSprite(
            owner,
            spriteId,
            animationIndex,
            worldPosition,
            heightInPixels,
            (int)((phase.NextBelow(frameCount) + playedFrameCount) % frameCount));
    }

    /// <summary>Gets the entity the effect belongs to, which selects its palette.</summary>
    internal GameEntity Owner
    {
        get;
    }

    /// <summary>Gets the effect sprite the effect is drawn from.</summary>
    internal int SpriteId
    {
        get;
    }

    /// <summary>Gets the looping animation the effect plays.</summary>
    internal int AnimationIndex
    {
        get;
    }

    /// <summary>Gets the point of the owner the effect sits on, in world pixels.</summary>
    internal Vector2 WorldPosition
    {
        get;
    }

    /// <summary>Gets the height the effect is drawn above that point, which may be negative.</summary>
    internal int HeightInPixels
    {
        get;
    }

    /// <summary>Gets the animation frame the effect currently shows.</summary>
    internal int FrameIndex
    {
        get;
    }
}
