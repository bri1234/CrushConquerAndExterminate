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
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Render;

/// <summary>
/// Resolves purely visual animation frames without changing persisted entity state.
/// </summary>
public static class EntityAnimationFrameResolver
{
    /// <summary>
    /// A common imported MOBD timing value, independent of the oil-patch animation.
    /// </summary>
    internal const uint MobdReferenceTimingValue = GameSpriteAnimationTiming.ReferenceTimingValue;

    /// <summary>
    /// The fixed frame rate of the synthetic oil-patch animation.
    /// </summary>
    internal const double ReferenceFramesPerSecond = 10;

    /// <summary>
    /// Resolves the displayed frame for one entity and animation.
    /// </summary>
    /// <param name="entity">The entity being rendered.</param>
    /// <param name="persistedFrameIndex">The entity's persisted frame selection.</param>
    /// <param name="frameCount">The number of frames in the resolved animation.</param>
    /// <param name="elapsedTime">The elapsed visual animation time.</param>
    /// <returns>The frame index to display.</returns>
    internal static int ResolveFrameIndex(
        GameEntity entity,
        int persistedFrameIndex,
        int frameCount,
        TimeSpan elapsedTime)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity is not OilPatch)
        {
            return persistedFrameIndex;
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsedTime, TimeSpan.Zero);

        long cycleDurationTicks = checked((long)Math.Round(
            frameCount / ReferenceFramesPerSecond * TimeSpan.TicksPerSecond,
            MidpointRounding.AwayFromZero));
        long cyclePositionTicks = elapsedTime.Ticks % cycleDurationTicks;
        int elapsedFrameCount = (int)(cyclePositionTicks * frameCount / cycleDurationTicks);
        int initialFrameIndex = GetInitialFrameIndex(entity.Id, frameCount);
        return (initialFrameIndex + elapsedFrameCount) % frameCount;
    }

    /// <summary>
    /// Resolves an animated layer using its imported MOBD timing and terminator.
    /// </summary>
    /// <param name="initialFrameIndex">The frame selected at zero elapsed time.</param>
    /// <param name="animation">The animation supplying timing, frames, and terminator.</param>
    /// <param name="elapsedTime">The elapsed visual animation time.</param>
    /// <returns>The looped or final displayed frame index.</returns>
    public static int ResolveMobdFrameIndex(
        int initialFrameIndex,
        GameSpriteAnimation animation,
        TimeSpan elapsedTime)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsedTime, TimeSpan.Zero);
        if ((uint)initialFrameIndex >= (uint)animation.Frames.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(initialFrameIndex));
        }

        if (animation.Frames.Count == 1)
        {
            return 0;
        }

        uint timingValue = animation.TimingValue;
        if (timingValue == 0)
        {
            return initialFrameIndex;
        }

        double framesPerSecond = GameSpriteAnimationTiming.GetFramesPerSecond(timingValue);
        long elapsedFrameCount = checked((long)Math.Floor(elapsedTime.TotalSeconds * framesPerSecond));
        long resolvedFrame = initialFrameIndex + elapsedFrameCount;
        return animation.IsLooping
            ? (int)(resolvedFrame % animation.Frames.Count)
            : (int)Math.Min(resolvedFrame, animation.Frames.Count - 1L);
    }

    /// <summary>
    /// Calculates the time required to display every frame of one MOBD animation once.
    /// </summary>
    /// <param name="animation">The animation supplying its frame count and MOBD timing.</param>
    /// <returns>The duration of one complete playback.</returns>
    public static TimeSpan GetMobdPlaybackDuration(GameSpriteAnimation animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        if (animation.Frames.Count == 0)
        {
            throw new ArgumentException("An animation must contain at least one frame.", nameof(animation));
        }

        if (animation.TimingValue == 0)
        {
            throw new ArgumentException("An animation must have a positive MOBD timing value.", nameof(animation));
        }

        return GameSpriteAnimationTiming.GetPlaybackDuration(
            animation.Frames.Count,
            animation.TimingValue);
    }

    /// <summary>
    /// Gets the entity-specific starting phase of one continuously looping animation.
    /// </summary>
    /// <param name="entity">The entity being rendered.</param>
    /// <param name="animation">The resolved animation.</param>
    /// <returns>The number of frames the loop of this entity is shifted by.</returns>
    internal static int GetLoopPhaseOffset(GameEntity entity, GameSpriteAnimation animation)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(animation);
        return animation.IsLooping && animation.Frames.Count > 1
            ? GetInitialFrameIndex(entity.Id, animation.Frames.Count)
            : 0;
    }

    /// <summary>
    /// Derives a stable pseudo-random initial frame from an entity identifier.
    /// </summary>
    /// <param name="entityId">The persistent entity identifier.</param>
    /// <param name="frameCount">The number of frames in the animation.</param>
    /// <returns>The zero-based initial frame index.</returns>
    private static int GetInitialFrameIndex(Guid entityId, int frameCount)
    {
        Span<byte> idBytes = stackalloc byte[16];
        entityId.TryWriteBytes(idBytes);

        const uint OffsetBasis = 2166136261;
        const uint Prime = 16777619;
        uint hash = OffsetBasis;
        foreach (byte value in idBytes)
        {
            hash ^= value;
            hash = unchecked(hash * Prime);
        }

        return (int)(hash % (uint)frameCount);
    }
}
