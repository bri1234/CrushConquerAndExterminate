/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using GameCoreLib;

namespace GameApp.Simulation;

/// <summary>Converts real elapsed time into bounded whole simulation ticks without changing game rules.</summary>
internal sealed class SimulationClock(bool arena = false)
{
    private const long TickDuration = 2 * TimeSpan.TicksPerSecond / GameRules.TicksPerSecond;
    private long _accumulator;
    private SimulationSpeed _speed = SimulationSpeed.Normal;

    /// <summary>Gets or sets pacing while preserving the fractional simulation tick already accumulated.</summary>
    internal SimulationSpeed Speed
    {
        get => _speed;
        set
        {
            if (!SimulationSpeeds.IsAllowed(value, arena))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            _speed = value;
        }
    }

    /// <summary>Returns the ticks due this update, bounding catch-up time so the interface stays responsive.</summary>
    internal int TakeTicks(TimeSpan elapsed, int maximumTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elapsed.Ticks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumTicks);
        long limit = ((long)maximumTicks + 1) * TickDuration;
        long scaled = Math.Min(elapsed.Ticks, limit) * (int)Speed;
        _accumulator = Math.Min(limit, _accumulator + scaled);
        int ticks = (int)Math.Min(maximumTicks, _accumulator / TickDuration);
        _accumulator -= ticks * TickDuration;
        return ticks;
    }

    /// <summary>Discards elapsed time after rollback or match replacement without changing the selected speed.</summary>
    internal void ResetElapsed() => _accumulator = 0;
}
