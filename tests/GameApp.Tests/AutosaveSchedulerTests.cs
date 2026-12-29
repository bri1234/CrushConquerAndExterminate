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

using GameApp.Saves;
using GameCoreLib;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies when the autosave interval considers a save due.
/// </summary>
public sealed class AutosaveSchedulerTests
{
    private const int TicksPerMinute = GameRules.TicksPerSecond * 60;

    /// <summary>
    /// Verifies that a save falls due exactly one interval after the previous one.
    /// </summary>
    [Fact]
    public void SaveIsDueAfterOneInterval()
    {
        var scheduler = new AutosaveScheduler();
        scheduler.Reset(0);

        Assert.False(scheduler.TryTakeDueSave(3 * TicksPerMinute - 1, intervalMinutes: 3));
        Assert.True(scheduler.TryTakeDueSave(3 * TicksPerMinute, intervalMinutes: 3));
        Assert.False(scheduler.TryTakeDueSave(3 * TicksPerMinute, intervalMinutes: 3));
        Assert.True(scheduler.TryTakeDueSave(6 * TicksPerMinute, intervalMinutes: 3));
    }

    /// <summary>
    /// Verifies that a match resumed in the middle waits a full interval.
    /// </summary>
    /// <remarks>
    /// Counting from zero would make a loaded save write another save on the frame it was
    /// loaded, and every following frame until the tick caught up with the interval.
    /// </remarks>
    [Fact]
    public void ResumedMatchWaitsAFullInterval()
    {
        var scheduler = new AutosaveScheduler();
        scheduler.Reset(50 * TicksPerMinute);

        Assert.False(scheduler.TryTakeDueSave(50 * TicksPerMinute, intervalMinutes: 3));
        Assert.False(scheduler.TryTakeDueSave(52 * TicksPerMinute, intervalMinutes: 3));
        Assert.True(scheduler.TryTakeDueSave(53 * TicksPerMinute, intervalMinutes: 3));
    }

    /// <summary>
    /// Verifies that a rewound match does not fire on every following frame.
    /// </summary>
    /// <remarks>
    /// The host rolls the simulation back after a failed tick, which moves the tick counter
    /// backwards under a scheduler that only ever expects it to grow.
    /// </remarks>
    [Fact]
    public void RewoundMatchStartsCountingAgain()
    {
        var scheduler = new AutosaveScheduler();
        scheduler.Reset(0);
        Assert.True(scheduler.TryTakeDueSave(3 * TicksPerMinute, intervalMinutes: 3));

        Assert.False(scheduler.TryTakeDueSave(2 * TicksPerMinute, intervalMinutes: 3));
        Assert.False(scheduler.TryTakeDueSave(4 * TicksPerMinute, intervalMinutes: 3));
        Assert.True(scheduler.TryTakeDueSave(5 * TicksPerMinute, intervalMinutes: 3));
    }

    /// <summary>
    /// Verifies that the interval of zero never saves.
    /// </summary>
    [Fact]
    public void DisabledIntervalNeverSaves()
    {
        var scheduler = new AutosaveScheduler();
        scheduler.Reset(0);

        Assert.False(scheduler.TryTakeDueSave(1000 * TicksPerMinute, intervalMinutes: 0));
    }

    /// <summary>
    /// Verifies that a shortened interval takes effect on the running match.
    /// </summary>
    [Fact]
    public void ChangedIntervalAppliesImmediately()
    {
        var scheduler = new AutosaveScheduler();
        scheduler.Reset(0);

        Assert.False(scheduler.TryTakeDueSave(2 * TicksPerMinute, intervalMinutes: 30));
        Assert.True(scheduler.TryTakeDueSave(2 * TicksPerMinute, intervalMinutes: 1));
    }

    /// <summary>
    /// Verifies that nothing is due before a match started or after it ended.
    /// </summary>
    [Fact]
    public void NothingIsDueWithoutARunningMatch()
    {
        var scheduler = new AutosaveScheduler();

        Assert.False(scheduler.IsRunning);
        Assert.False(scheduler.TryTakeDueSave(1000 * TicksPerMinute, intervalMinutes: 1));

        scheduler.Reset(0);
        Assert.True(scheduler.IsRunning);

        scheduler.Stop();
        Assert.False(scheduler.IsRunning);
        Assert.False(scheduler.TryTakeDueSave(1000 * TicksPerMinute, intervalMinutes: 1));
    }
}
