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

using GameApp.UI;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies DPI-derived display scaling.
/// </summary>
public sealed class GameDisplayScaleTests
{
    /// <summary>
    /// Converts effective monitor DPI to a scale relative to Windows' 96-DPI baseline.
    /// </summary>
    [Theory]
    [InlineData(96u, 1f)]
    [InlineData(120u, 1.25f)]
    [InlineData(144u, 1.5f)]
    [InlineData(192u, 2f)]
    public void ScaleFollowsEffectiveMonitorDpi(uint dpi, float expectedScale)
    {
        Assert.Equal(expectedScale, DisplayScaleProvider.GetScaleFromDpi(dpi));
    }

    /// <summary>
    /// Scales logical pixels with the explicit DPI factor rather than a viewport size.
    /// </summary>
    [Fact]
    public void LogicalPixelsUseExplicitDisplayScale()
    {
        Assert.Equal(40, GameDisplayScale.ScalePixels(40, 1f));
        Assert.Equal(80, GameDisplayScale.ScalePixels(40, 2f));
    }
}
