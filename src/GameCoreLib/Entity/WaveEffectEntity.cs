/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Entity;

/// <summary>
/// Represents the expanding procedural ring emitted by a wave weapon.
/// </summary>
public sealed class WaveEffectEntity : GameEntity
{
    /// <summary>Gets the positive largest radius in pixels.</summary>
    public int MaximumRadiusInPixels
    {
        get;
    }

    /// <summary>Gets the positive lifetime in simulation ticks.</summary>
    public int DurationTicks
    {
        get;
    }

    /// <summary>Gets the completed simulation ticks.</summary>
    public int ElapsedTicks
    {
        get; private set;
    }

    /// <summary>Gets whether the wave has completely expanded.</summary>
    public bool IsComplete => ElapsedTicks >= DurationTicks;

    /// <summary>Gets the current radius in pixels.</summary>
    public int RadiusInPixels =>
        (int)((long)MaximumRadiusInPixels * ElapsedTicks / DurationTicks);

    /// <summary>
    /// Creates an expanding wave at one world position.
    /// </summary>
    /// <param name="position">The centre of the wave.</param>
    /// <param name="ownerId">The player that emitted the wave.</param>
    /// <param name="maximumRadiusInPixels">The positive final radius.</param>
    /// <param name="durationTicks">The positive lifetime.</param>
    public WaveEffectEntity(
        FixedVector2 position,
        int ownerId,
        int maximumRadiusInPixels,
        int durationTicks)
        : base(position, ownerId, spriteId: 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumRadiusInPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationTicks);
        MaximumRadiusInPixels = maximumRadiusInPixels;
        DurationTicks = durationTicks;
    }

    /// <summary>Advances the wave by one deterministic simulation tick.</summary>
    internal void AdvanceTick()
    {
        if (!IsComplete)
        {
            ElapsedTicks++;
        }
    }

    /// <summary>Restores the elapsed time from persistent state.</summary>
    /// <param name="elapsedTicks">The elapsed ticks from zero through the duration.</param>
    internal void RestoreElapsedTicks(int elapsedTicks)
    {
        if ((uint)elapsedTicks > (uint)DurationTicks)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsedTicks));
        }

        ElapsedTicks = elapsedTicks;
    }
}
