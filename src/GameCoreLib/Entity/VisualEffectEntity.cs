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

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Entity;

/// <summary>
/// Represents a transient visual effect advanced by deterministic simulation ticks.
/// </summary>
public sealed class VisualEffectEntity : GameEntity
{
    /// <summary>Presentation-only launch data for the first instants of a visible bullet impact.</summary>
    internal (Guid Shooter, FixedVector2 Origin, int Height)? Tracer { get; init; }

    /// <summary>
    /// Gets the positive number of frames in the effect animation.
    /// </summary>
    public int FrameCount
    {
        get;
    }

    /// <summary>Gets the positive decoded MOBD timing value used for playback.</summary>
    public uint TimingValue
    {
        get;
    }

    /// <summary>
    /// Gets the number of simulation ticks the effect stays on screen.
    /// </summary>
    /// <remarks>
    /// The duration is derived from the animation's MOBD frame count and timing metadata.
    /// </remarks>
    public int DurationTicks
    {
        get;
    }

    /// <summary>
    /// Gets the number of completed effect ticks.
    /// </summary>
    public int ElapsedTicks
    {
        get; private set;
    }

    /// <summary>
    /// Gets or sets the weapon whose impact created this effect, or minus one.
    /// </summary>
    /// <remarks>
    /// Presentation reads it to play the weapon's impact sound. Explosions that no weapon
    /// caused, such as a destroyed building, leave it unset.
    /// </remarks>
    public int SourceWeaponId { get; set; } = -1;

    /// <summary>Gets or sets the direct SOUN slot emitted when the effect appears, or minus one.</summary>
    public int SoundId { get; set; } = -1;

    /// <summary>Gets or sets the non-negative height used to lift the effect's visual anchor.</summary>
    public int HeightInPixels
    {
        get; set;
    }

    /// <summary>
    /// Gets whether the effect has reached its end and can be removed.
    /// </summary>
    public bool IsComplete => ElapsedTicks >= DurationTicks;

    /// <summary>
    /// Creates a transient visual effect at one world position.
    /// </summary>
    /// <param name="position">The effect position in world pixels.</param>
    /// <param name="ownerId">The owner whose palette is used.</param>
    /// <param name="spriteId">The stable CCS effect sprite identifier.</param>
    /// <param name="animationIndex">The direct animation index.</param>
    /// <param name="frameCount">The positive number of animation frames.</param>
    public VisualEffectEntity(
        FixedVector2 position,
        int ownerId,
        int spriteId,
        int animationIndex,
        int frameCount)
        : this(
            position,
            ownerId,
            spriteId,
            animationIndex,
            frameCount,
            DefaultTimingValue)
    {
    }

    /// <summary>Creates a transient visual effect using exact MOBD playback metadata.</summary>
    /// <param name="position">The effect position in world pixels.</param>
    /// <param name="ownerId">The owner whose palette is used.</param>
    /// <param name="spriteId">The stable CCS effect sprite identifier.</param>
    /// <param name="animationIndex">The direct animation index.</param>
    /// <param name="frameCount">The positive number of animation frames.</param>
    /// <param name="timingValue">The positive decoded MOBD timing value.</param>
    public VisualEffectEntity(
        FixedVector2 position,
        int ownerId,
        int spriteId,
        int animationIndex,
        int frameCount,
        uint timingValue)
        : base(position, ownerId, spriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(animationIndex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfZero(timingValue);
        AnimationIndex = animationIndex;
        FrameCount = frameCount;
        TimingValue = timingValue;
        DurationTicks = ToDurationTicks(frameCount, timingValue);
    }

    /// <summary>
    /// Converts an animation length in frames into the ticks it occupies.
    /// </summary>
    /// <param name="frameCount">The positive number of animation frames.</param>
    /// <returns>The positive number of simulation ticks, rounded up.</returns>
    public static int ToDurationTicks(int frameCount)
        => ToDurationTicks(frameCount, DefaultTimingValue);

    /// <summary>Converts exact MOBD playback metadata into deterministic simulation ticks.</summary>
    /// <param name="frameCount">The positive number of animation frames.</param>
    /// <param name="timingValue">The positive decoded MOBD timing value.</param>
    /// <returns>The positive number of simulation ticks, rounded up.</returns>
    public static int ToDurationTicks(int frameCount, uint timingValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfZero(timingValue);
        return GameSpriteAnimationTiming.GetScaledPlaybackTickCount(
            frameCount,
            timingValue,
            GameRules.TicksPerSecond,
            playbackSpeedDivisor: 1);
    }

    /// <summary>The MOBD timing value representing the historical 30-Hz effect default.</summary>
    private const uint DefaultTimingValue =
        GameSpriteAnimationTiming.ReferenceTimingValue * 3;

    /// <summary>
    /// Advances the effect by one frame and deterministic simulation tick.
    /// </summary>
    internal void AdvanceTick()
    {
        if (IsComplete)
        {
            return;
        }

        ElapsedTicks++;
        FrameIndex = ToFrameIndex(ElapsedTicks);
    }

    /// <summary>
    /// Selects the animation frame shown after a number of elapsed ticks.
    /// </summary>
    /// <param name="elapsedTicks">The non-negative elapsed tick count.</param>
    /// <returns>The frame index, clamped to the last frame.</returns>
    internal int ToFrameIndex(int elapsedTicks) => GameSpriteAnimationTiming.GetFrameIndex(
        elapsedTicks,
        FrameCount,
        TimingValue,
        GameRules.TicksPerSecond);

    /// <summary>
    /// Restores the elapsed effect time read from persistent state.
    /// </summary>
    /// <param name="elapsedTicks">The elapsed ticks from zero through the duration.</param>
    internal void RestoreElapsedTicks(int elapsedTicks)
    {
        if ((uint)elapsedTicks > (uint)DurationTicks)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsedTicks));
        }

        ElapsedTicks = elapsedTicks;
        FrameIndex = ToFrameIndex(elapsedTicks);
    }
}
