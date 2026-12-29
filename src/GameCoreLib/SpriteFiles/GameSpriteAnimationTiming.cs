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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Calculates playback timing from imported MOBD animation metadata.
/// </summary>
internal static class GameSpriteAnimationTiming
{
    /// <summary>A common imported MOBD value, also used when effect metadata is missing.</summary>
    internal const uint ReferenceTimingValue = 0x1DD867;

    /// <summary>The animation accumulator's frame threshold.</summary>
    internal const long FrameThreshold = 0x80000000L;

    /// <summary>The scheduler rate at normal speed.</summary>
    internal const int StepsPerSecond = 30;

    /// <summary>Gets the normal-speed decrement from an already decoded MOBD value.</summary>
    internal static uint GetOriginalStep(uint timingValue)
    {
        ArgumentOutOfRangeException.ThrowIfZero(timingValue);
        return Math.Min(unchecked(timingValue * 512u), (uint)FrameThreshold);
    }

    /// <summary>
    /// Calculates the number of frames displayed per second.
    /// </summary>
    /// <param name="timingValue">The decoded positive MOBD timing value.</param>
    /// <returns>The animation frame rate.</returns>
    internal static double GetFramesPerSecond(uint timingValue)
    {
        ArgumentOutOfRangeException.ThrowIfZero(timingValue);
        return GetOriginalStep(timingValue) * (double)StepsPerSecond / FrameThreshold;
    }

    /// <summary>
    /// Calculates the time required to display every frame once.
    /// </summary>
    /// <param name="frameCount">The positive number of animation frames.</param>
    /// <param name="timingValue">The decoded positive MOBD timing value.</param>
    /// <returns>The duration of one complete playback.</returns>
    internal static TimeSpan GetPlaybackDuration(int frameCount, uint timingValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        double framesPerSecond = GetFramesPerSecond(timingValue);
        long durationTicks = checked((long)Math.Ceiling(
            frameCount / framesPerSecond * TimeSpan.TicksPerSecond));
        return TimeSpan.FromTicks(Math.Max(1, durationTicks));
    }

    /// <summary>
    /// Calculates the deterministic simulation ticks required for one scaled playback.
    /// </summary>
    /// <param name="frameCount">The positive number of animation frames.</param>
    /// <param name="timingValue">The decoded positive MOBD timing value.</param>
    /// <param name="simulationTicksPerSecond">The positive simulation tick rate.</param>
    /// <param name="playbackSpeedDivisor">The positive factor by which playback is slowed.</param>
    /// <returns>The rounded-up simulation duration.</returns>
    internal static int GetScaledPlaybackTickCount(
        int frameCount,
        uint timingValue,
        int simulationTicksPerSecond,
        int playbackSpeedDivisor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfZero(timingValue);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(simulationTicksPerSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(playbackSpeedDivisor);

        long numerator = checked(
            (long)frameCount *
            FrameThreshold *
            simulationTicksPerSecond *
            playbackSpeedDivisor);
        long denominator = checked((long)GetOriginalStep(timingValue) * StepsPerSecond);
        return checked((int)((numerator + denominator - 1) / denominator));
    }

    /// <summary>Calculates the animation frame displayed after deterministic simulation ticks.</summary>
    /// <param name="elapsedTicks">The non-negative elapsed simulation ticks.</param>
    /// <param name="frameCount">The positive number of animation frames.</param>
    /// <param name="timingValue">The decoded positive MOBD timing value.</param>
    /// <param name="simulationTicksPerSecond">The positive simulation tick rate.</param>
    /// <returns>The frame index clamped to the last animation frame.</returns>
    internal static int GetFrameIndex(
        int elapsedTicks,
        int frameCount,
        uint timingValue,
        int simulationTicksPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elapsedTicks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfZero(timingValue);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(simulationTicksPerSecond);

        long numerator = checked(
            (long)elapsedTicks * GetOriginalStep(timingValue) * StepsPerSecond);
        long denominator = checked(
            (long)FrameThreshold * simulationTicksPerSecond);
        long frameIndex = numerator / denominator;
        return (int)Math.Min(frameIndex, frameCount - 1L);
    }
}
