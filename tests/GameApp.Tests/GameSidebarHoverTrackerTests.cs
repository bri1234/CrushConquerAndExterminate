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

using GameApp.Sidebar;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the stable-pointer delay used by sidebar hover popups.
/// </summary>
public sealed class GameSidebarHoverTrackerTests
{
    private static readonly GameSidebarHoverTarget FirstTarget = new(
        GameSidebarHoverTargetKind.Product,
        6,
        Guid.Empty,
        "Machine Gunner 100",
        new Rectangle(100, 100, 40, 40));

    /// <summary>Shows a target only after the complete delay.</summary>
    [Fact]
    public void StableTargetBecomesVisibleAfterDelay()
    {
        var tracker = new GameSidebarHoverTracker();

        tracker.Update(FirstTarget, TimeSpan.Zero);
        tracker.Update(FirstTarget, GameSidebarHoverTracker.HoverDelay - TimeSpan.FromMilliseconds(1));
        Assert.Null(tracker.VisibleTarget);

        tracker.Update(FirstTarget, TimeSpan.FromMilliseconds(1));
        Assert.Equal(FirstTarget, tracker.VisibleTarget);
    }

    /// <summary>Changing icons restarts the hover delay and hides the old popup.</summary>
    [Fact]
    public void DifferentTargetRestartsDelay()
    {
        var tracker = new GameSidebarHoverTracker();
        tracker.Update(FirstTarget, TimeSpan.Zero);
        tracker.Update(FirstTarget, GameSidebarHoverTracker.HoverDelay);
        Assert.NotNull(tracker.VisibleTarget);

        GameSidebarHoverTarget second = FirstTarget with
        {
            ItemId = 7,
            Text = "Berserker 100"
        };
        tracker.Update(second, TimeSpan.FromSeconds(1));

        Assert.Null(tracker.VisibleTarget);
    }

    /// <summary>Leaving every icon clears the candidate and visible popup.</summary>
    [Fact]
    public void EmptyTargetClearsPopup()
    {
        var tracker = new GameSidebarHoverTracker();
        tracker.Update(FirstTarget, TimeSpan.Zero);
        tracker.Update(FirstTarget, GameSidebarHoverTracker.HoverDelay);

        tracker.Update(null, TimeSpan.Zero);

        Assert.Null(tracker.VisibleTarget);
    }

    /// <summary>Rejects elapsed time that would move the delay backwards.</summary>
    [Fact]
    public void NegativeElapsedTimeIsRejected()
    {
        var tracker = new GameSidebarHoverTracker();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            tracker.Update(FirstTarget, TimeSpan.FromMilliseconds(-1)));
    }
}
