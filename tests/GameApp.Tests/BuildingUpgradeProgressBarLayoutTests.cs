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

using GameApp.BuildingInteraction;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies geometry of the right-pointing building-upgrade progress bar.
/// </summary>
public sealed class BuildingUpgradeProgressBarLayoutTests
{
    /// <summary>
    /// Centers the bar above the building and offsets it by the visible world origin.
    /// </summary>
    [Fact]
    public void BarIsCenteredAboveBuilding()
    {
        Rectangle bounds = BuildingUpgradeProgressBarLayout.GetBounds(
            new Rectangle(100, 80, 96, 96),
            new Rectangle(32, 16, 640, 480));

        Assert.Equal(new Rectangle(76, 49, 80, 12), bounds);
    }

    /// <summary>
    /// Forms a symmetric beveled frame that reaches its maximum width in the center rows.
    /// </summary>
    [Fact]
    public void FrameRowsAreSymmetricallyBeveled()
    {
        var bounds = new Rectangle(10, 20, 80, 12);
        Assert.Equal(new[] { 72, 74, 76, 78, 80, 80, 80, 80, 78, 76, 74, 72 },
            Enumerable.Range(0, BuildingUpgradeProgressBarLayout.Height)
                .Select(row => BuildingUpgradeProgressBarLayout.GetFrameRowBounds(bounds, row).Width));
    }

    /// <summary>
    /// Advances through twenty visual states and fills eighteen chevron segments.
    /// </summary>
    [Fact]
    public void FilledSegmentsFollowTwentyProgressStates()
    {
        Assert.Equal(0, BuildingUpgradeProgressBarLayout.GetProgressState(Fixed64.Zero));
        Assert.Equal(0, BuildingUpgradeProgressBarLayout.GetFilledSegmentCount(Fixed64.Zero));
        Assert.Equal(9, BuildingUpgradeProgressBarLayout.GetProgressState(
            Fixed64.FromRaw(Fixed64.OneRaw / 2)));
        Assert.Equal(9, BuildingUpgradeProgressBarLayout.GetFilledSegmentCount(
            Fixed64.FromRaw(Fixed64.OneRaw / 2)));
        Assert.Equal(19, BuildingUpgradeProgressBarLayout.GetProgressState(
            Fixed64.FromRaw(Fixed64.OneRaw)));
        Assert.Equal(18, BuildingUpgradeProgressBarLayout.GetFilledSegmentCount(
            Fixed64.FromRaw(Fixed64.OneRaw)));
    }

    /// <summary>
    /// Offsets the two-pixel chevron strokes to form a right-pointing arrow.
    /// </summary>
    [Fact]
    public void ChevronStrokesPointRight()
    {
        var bounds = new Rectangle(10, 20, 80, 12);

        Assert.Equal(new Rectangle(14, 23, 2, 1),
            BuildingUpgradeProgressBarLayout.GetChevronBounds(bounds, row: 3, segment: 0));
        Assert.Equal(new Rectangle(16, 25, 2, 1),
            BuildingUpgradeProgressBarLayout.GetChevronBounds(bounds, row: 5, segment: 0));
        Assert.Equal(new Rectangle(18, 23, 2, 1),
            BuildingUpgradeProgressBarLayout.GetChevronBounds(bounds, row: 3, segment: 1));
    }
}
