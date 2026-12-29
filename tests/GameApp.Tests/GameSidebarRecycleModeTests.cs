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
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies activation and cancellation of the sidebar recycle command.
/// </summary>
public sealed class GameSidebarRecycleModeTests
{
    /// <summary>
    /// Toggles on repeated left-button activations and deactivates explicitly.
    /// </summary>
    [Fact]
    public void ToggleAndDeactivateControlActiveState()
    {
        var mode = new GameSidebarRecycleMode();

        Assert.False(mode.IsActive);

        mode.Toggle();
        Assert.True(mode.IsActive);

        mode.Toggle();
        Assert.False(mode.IsActive);

        mode.Toggle();
        mode.Deactivate();
        Assert.False(mode.IsActive);
    }
}
