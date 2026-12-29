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

namespace GameCoreLib.Buildings;

/// <summary>
/// Describes one vehicle-to-building transformation animation and its deterministic playback.
/// </summary>
public sealed class BuildingTransformationAnimation
{
    /// <summary>The factor that retains the native transformation playback speed.</summary>
    internal const int PlaybackSpeedDivisor = 1;

    /// <summary>Gets the direct MOBD animation index.</summary>
    public int AnimationIndex
    {
        get;
    }

    /// <summary>Gets the number of frames played before the transformation completes.</summary>
    public int FrameCount
    {
        get;
    }

    /// <summary>Gets the decoded MOBD timing value.</summary>
    public uint TimingValue
    {
        get;
    }

    /// <summary>Gets the simulation duration of one complete native-speed playback.</summary>
    public int DurationTicks
    {
        get;
    }

    /// <summary>
    /// Creates transformation playback metadata.
    /// </summary>
    /// <param name="animationIndex">The direct MOBD animation index.</param>
    /// <param name="frameCount">The positive number of frames in the animation.</param>
    /// <param name="timingValue">The decoded positive MOBD timing value.</param>
    internal BuildingTransformationAnimation(
        int animationIndex,
        int frameCount,
        uint timingValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(animationIndex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfZero(timingValue);

        AnimationIndex = animationIndex;
        FrameCount = frameCount;
        TimingValue = timingValue;
        DurationTicks = GameSpriteAnimationTiming.GetScaledPlaybackTickCount(
            frameCount,
            timingValue,
            GameRules.TicksPerSecond,
            PlaybackSpeedDivisor);
    }

    /// <summary>
    /// Converts deterministic state ticks to native visual animation time.
    /// </summary>
    /// <param name="stateElapsedTicks">The elapsed transformation state ticks.</param>
    /// <returns>The elapsed time supplied to MOBD frame selection.</returns>
    internal TimeSpan GetElapsedAnimationTime(int stateElapsedTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stateElapsedTicks);
        long ticks = (long)stateElapsedTicks * TimeSpan.TicksPerSecond /
            (GameRules.TicksPerSecond * PlaybackSpeedDivisor);
        return TimeSpan.FromTicks(ticks);
    }

    /// <summary>
    /// Determines whether one complete animation playback has elapsed.
    /// </summary>
    /// <param name="stateElapsedTicks">The elapsed transformation state ticks.</param>
    /// <returns><see langword="true"/> after every animation frame has been displayed.</returns>
    internal bool IsComplete(int stateElapsedTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stateElapsedTicks);
        return stateElapsedTicks >= DurationTicks;
    }
}
