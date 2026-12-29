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

namespace GameCoreLib.Actions;

/// <summary>
/// Describes the undirected idle pose of one infantry definition and its playback length.
/// </summary>
internal sealed class UnitIdlePoseAnimation
{
    /// <summary>The factor that retains the native pose playback speed.</summary>
    private const int PlaybackSpeedDivisor = 1;

    /// <summary>Gets the direct MOBD selector relative to the body sprite root.</summary>
    internal int Selector
    {
        get;
    }

    /// <summary>Gets the number of frames of the pose sequence.</summary>
    internal int FrameCount
    {
        get;
    }

    /// <summary>Gets the decoded MOBD timing value.</summary>
    internal uint TimingValue
    {
        get;
    }

    /// <summary>Gets whether the sequence is marked as a loop.</summary>
    internal bool IsLooping
    {
        get;
    }

    /// <summary>Gets the simulation duration of one complete playback.</summary>
    internal int DurationTicks
    {
        get;
    }

    /// <summary>
    /// Creates the playback metadata of one idle pose.
    /// </summary>
    /// <param name="selector">The non-negative direct MOBD selector.</param>
    /// <param name="frameCount">The positive number of frames in the sequence.</param>
    /// <param name="timingValue">The decoded positive MOBD timing value.</param>
    /// <param name="isLooping">Whether the sequence terminator marks a loop.</param>
    internal UnitIdlePoseAnimation(int selector, int frameCount, uint timingValue, bool isLooping)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(selector);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        ArgumentOutOfRangeException.ThrowIfZero(timingValue);

        Selector = selector;
        FrameCount = frameCount;
        TimingValue = timingValue;
        IsLooping = isLooping;
        DurationTicks = GameSpriteAnimationTiming.GetScaledPlaybackTickCount(
            frameCount,
            timingValue,
            GameRules.TicksPerSecond,
            PlaybackSpeedDivisor);
    }
}
