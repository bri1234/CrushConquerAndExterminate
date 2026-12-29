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
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the compact text of the prototype capacity window.
/// </summary>
public sealed class GameSidebarPrototypeTextTests
{
    /// <summary>
    /// Displays the remaining load capacity and the complete design price.
    /// </summary>
    [Fact]
    public void CapacityTextContainsRemainingCapacityAndPrice()
    {
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Large, 9)
            .WithSupportModule(33, isMounted: true);

        Assert.Equal("Free load 6   Cost $1300", GameSidebarPrototypeText.GetCapacityText(configuration));
    }

    /// <summary>
    /// Keeps the labels when the load capacity is exhausted.
    /// </summary>
    [Fact]
    public void CapacityTextLabelsBothNumbers()
    {
        Assert.Equal("Free load 2   Cost $500", GameSidebarPrototypeText.GetCapacityText(
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9)));
        Assert.Equal("Free load 0   Cost $2200", GameSidebarPrototypeText.GetCapacityText(
            new PrototypeConfiguration(PrototypeChassisSize.Medium, 6)));
    }
}
