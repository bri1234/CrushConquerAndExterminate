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

using System.Diagnostics;

namespace GameApp.Application;

/// <summary>
/// Contains smoothed timing values for the debug performance overlay.
/// </summary>
/// <param name="HasSamples">Whether at least one frame has been measured.</param>
/// <param name="FrameMilliseconds">The smoothed complete frame duration in milliseconds.</param>
/// <param name="DrawMilliseconds">The smoothed CPU duration of the draw callback in milliseconds.</param>
/// <param name="FramesPerSecond">The frame rate derived from the smoothed frame duration.</param>
/// <param name="DrawBudgetPercentage">The draw duration as a percentage of the target frame duration.</param>
internal readonly record struct FramePerformanceMetrics(
    bool HasSamples,
    double FrameMilliseconds,
    double DrawMilliseconds,
    double FramesPerSecond,
    double DrawBudgetPercentage);

/// <summary>
/// Measures and smooths frame and CPU draw durations for diagnostics.
/// </summary>
internal sealed class FramePerformanceMonitor
{
    private const double SmoothingFactor = 0.1;

    private long _drawStartTimestamp;
    private bool _isDrawMeasurementActive;
    private bool _hasSamples;
    private double _frameMilliseconds;
    private double _drawMilliseconds;

    /// <summary>
    /// Starts measuring the current draw callback.
    /// </summary>
    /// <returns>Wall time since the last draw started, including presentation and all updates.</returns>
    internal TimeSpan BeginDraw()
    {
        long previous = _drawStartTimestamp;
        _drawStartTimestamp = Stopwatch.GetTimestamp();
        _isDrawMeasurementActive = true;
        return previous == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(previous, _drawStartTimestamp);
    }

    /// <summary>
    /// Completes the current draw measurement and records one frame sample.
    /// </summary>
    /// <param name="elapsedFrameTime">The wall time between successive draw calls.</param>
    internal void EndDraw(TimeSpan elapsedFrameTime)
    {
        if (!_isDrawMeasurementActive)
        {
            return;
        }

        TimeSpan drawTime = Stopwatch.GetElapsedTime(_drawStartTimestamp);
        _isDrawMeasurementActive = false;
        if (elapsedFrameTime > TimeSpan.Zero) RecordSample(elapsedFrameTime, drawTime);
    }

    /// <summary>
    /// Records and smooths an explicit timing sample.
    /// </summary>
    /// <param name="elapsedFrameTime">The non-negative complete frame duration.</param>
    /// <param name="drawTime">The non-negative CPU draw duration.</param>
    internal void RecordSample(TimeSpan elapsedFrameTime, TimeSpan drawTime)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsedFrameTime, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(drawTime, TimeSpan.Zero);

        double frameMilliseconds = elapsedFrameTime.TotalMilliseconds;
        double drawMilliseconds = drawTime.TotalMilliseconds;
        if (!_hasSamples)
        {
            _frameMilliseconds = frameMilliseconds;
            _drawMilliseconds = drawMilliseconds;
            _hasSamples = true;
            return;
        }

        _frameMilliseconds += (frameMilliseconds - _frameMilliseconds) * SmoothingFactor;
        _drawMilliseconds += (drawMilliseconds - _drawMilliseconds) * SmoothingFactor;
    }

    /// <summary>
    /// Creates the current performance snapshot for a target frame duration.
    /// </summary>
    /// <param name="targetFrameTime">The positive target duration of one frame.</param>
    /// <returns>The current smoothed timing values.</returns>
    internal FramePerformanceMetrics GetMetrics(TimeSpan targetFrameTime)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(targetFrameTime, TimeSpan.Zero);

        double framesPerSecond = _frameMilliseconds > 0
            ? 1000 / _frameMilliseconds
            : 0;
        double drawBudgetPercentage =
            _drawMilliseconds / targetFrameTime.TotalMilliseconds * 100;
        return new FramePerformanceMetrics(
            _hasSamples,
            _frameMilliseconds,
            _drawMilliseconds,
            framesPerSecond,
            drawBudgetPercentage);
    }

    /// <summary>
    /// Clears all collected timing samples.
    /// </summary>
    internal void Reset()
    {
        _drawStartTimestamp = 0;
        _isDrawMeasurementActive = false;
        _hasSamples = false;
        _frameMilliseconds = 0;
        _drawMilliseconds = 0;
    }
}
