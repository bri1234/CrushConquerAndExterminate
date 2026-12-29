/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Combat;

/// <summary>Maps the combat clock onto simulation ticks without rounding each delay.</summary>
internal static class CombatTiming
{
    /// <summary>The combat scheduler frequency.</summary>
    internal const int StepsPerSecond = 30;

    /// <summary>Projects remaining 30 Hz steps into simulation ticks for presentation and AI.</summary>
    internal static int ToSimulationTicks(int steps) =>
        checked((int)(((long)steps * GameRules.TicksPerSecond + StepsPerSecond - 1) / StepsPerSecond));

    /// <summary>Converts an explicitly assigned simulation duration into 30 Hz steps.</summary>
    internal static int FromSimulationTicks(int ticks) =>
        checked((int)((long)ticks * StepsPerSecond / GameRules.TicksPerSecond));

    /// <summary>Precomputes frame arrivals and the end event of the animation accumulator.</summary>
    internal static int[] CreateFrameSteps(int frameCount, uint timingValue, uint mountStep)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        uint nativeStep = GameSpriteAnimationTiming.GetOriginalStep(timingValue);
        uint step = GetFrameStep(timingValue, mountStep);
        ArgumentOutOfRangeException.ThrowIfZero(step);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(step, (uint)GameSpriteAnimationTiming.FrameThreshold);
        var arrivals = new int[frameCount + 1];
        for (int frame = 1; frame <= frameCount; frame++)
        {
            long distance = frame * GameSpriteAnimationTiming.FrameThreshold - nativeStep;
            arrivals[frame] = checked((int)((distance + step - 1) / step + 1));
        }
        return arrivals;
    }

    /// <summary>Gets the accumulator decrement that advances a firing animation on every 30 Hz step.</summary>
    /// <param name="timingValue">The decoded MOBD timing value of the animation.</param>
    /// <param name="mountStep">The weapon mount's firing-rate override, or zero for the animation's own rate.</param>
    /// <returns>The decrement; a frame ends after <see cref="GameSpriteAnimationTiming.FrameThreshold"/>.</returns>
    internal static uint GetFrameStep(uint timingValue, uint mountStep) =>
        mountStep == 0 ? GameSpriteAnimationTiming.GetOriginalStep(timingValue) : mountStep;
}
