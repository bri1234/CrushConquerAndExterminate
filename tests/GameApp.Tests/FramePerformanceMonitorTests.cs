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

using GameApp.Application;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies smoothing and derived values for the debug performance overlay.
/// </summary>
public sealed class FramePerformanceMonitorTests
{
    /// <summary>
    /// Derives frame rate and draw-budget utilization from the first sample.
    /// </summary>
    [Fact]
    public void FirstSampleProducesExpectedMetrics()
    {
        var monitor = new FramePerformanceMonitor();
        monitor.RecordSample(
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(4));

        FramePerformanceMetrics metrics = monitor.GetMetrics(
            TimeSpan.FromMilliseconds(16));

        Assert.True(metrics.HasSamples);
        Assert.Equal(20, metrics.FrameMilliseconds);
        Assert.Equal(4, metrics.DrawMilliseconds);
        Assert.Equal(50, metrics.FramesPerSecond);
        Assert.Equal(25, metrics.DrawBudgetPercentage);
    }

    /// <summary>
    /// Smooths later samples to keep the on-screen values readable.
    /// </summary>
    [Fact]
    public void LaterSamplesUseExponentialSmoothing()
    {
        var monitor = new FramePerformanceMonitor();
        monitor.RecordSample(
            TimeSpan.FromMilliseconds(10),
            TimeSpan.FromMilliseconds(2));
        monitor.RecordSample(
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(6));

        FramePerformanceMetrics metrics = monitor.GetMetrics(
            TimeSpan.FromMilliseconds(20));

        Assert.Equal(11, metrics.FrameMilliseconds, precision: 6);
        Assert.Equal(2.4, metrics.DrawMilliseconds, precision: 6);
        Assert.Equal(1000d / 11d, metrics.FramesPerSecond, precision: 6);
        Assert.Equal(12, metrics.DrawBudgetPercentage, precision: 6);
    }

    /// <summary>
    /// Clears all previous samples before a newly opened debug overlay collects data.
    /// </summary>
    [Fact]
    public void ResetClearsCollectedMetrics()
    {
        var monitor = new FramePerformanceMonitor();
        monitor.RecordSample(
            TimeSpan.FromMilliseconds(10),
            TimeSpan.FromMilliseconds(2));

        monitor.Reset();

        FramePerformanceMetrics metrics = monitor.GetMetrics(
            TimeSpan.FromMilliseconds(16));
        Assert.False(metrics.HasSamples);
        Assert.Equal(0, metrics.FrameMilliseconds);
        Assert.Equal(0, metrics.DrawMilliseconds);
    }
}
