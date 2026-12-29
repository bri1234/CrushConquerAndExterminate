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
using GameApp.GameScreen;
using GameApp.Sidebar;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the unlock and toggle state of the sidebar map button.
/// </summary>
public sealed class GameSidebarMinimapModeTests
{
    /// <summary>
    /// Ignores the toggle while the player's research has not unlocked the minimap.
    /// </summary>
    [Fact]
    public void ToggleDoesNothingWhileTheMinimapIsLocked()
    {
        var mode = new GameSidebarMinimapMode();

        mode.Toggle();

        Assert.False(mode.IsAvailable);
        Assert.False(mode.IsVisible);
    }

    /// <summary>
    /// Shows and hides the minimap once the research unlocked it.
    /// </summary>
    [Fact]
    public void ToggleShowsAndHidesTheUnlockedMinimap()
    {
        var mode = new GameSidebarMinimapMode();
        mode.SetAvailable(true);

        mode.Toggle();
        Assert.True(mode.IsVisible);

        mode.Toggle();
        Assert.False(mode.IsVisible);
    }

    /// <summary>
    /// Closes an open minimap when the last weapons building is lost.
    /// </summary>
    [Fact]
    public void LosingTheUnlockClosesAnOpenMinimap()
    {
        var mode = new GameSidebarMinimapMode();
        mode.SetAvailable(true);
        mode.Toggle();

        mode.SetAvailable(false);

        Assert.False(mode.IsAvailable);
        Assert.False(mode.IsVisible);
    }

    /// <summary>
    /// Keeps every stored size name readable and falls back for an unknown one.
    /// </summary>
    [Fact]
    public void StoredMinimapSizeNamesRoundTrip()
    {
        foreach (MinimapSize size in Enum.GetValues<MinimapSize>())
        {
            Assert.Equal(size, GameSettings.ParseMinimapSize(size.ToString()));
        }

        Assert.Equal(GameSettings.DefaultMinimapSize, GameSettings.ParseMinimapSize(null));
        Assert.Equal(GameSettings.DefaultMinimapSize, GameSettings.ParseMinimapSize("Gigantic"));
        Assert.Equal(MinimapSize.Normal, GameSettings.DefaultMinimapSize);
    }
}
