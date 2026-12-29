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
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the scaled popup placement beside sidebar icons.
/// </summary>
public sealed class GameSidebarHoverPopupLayoutTests
{
    /// <summary>Places a dynamically sized panel directly left of its icon.</summary>
    [Fact]
    public void PanelIsPlacedLeftOfHoveredIcon()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        var iconBounds = new Rectangle(1200, 80, 40, 40);

        Rectangle panel = GameSidebarHoverPopupLayout.GetPanelBounds(
            new UiMetrics(viewport, 1f),
            iconBounds,
            new Vector2(100, 14));

        Assert.Equal(new Rectangle(1090, 82, 110, 32), panel);
        Assert.Equal(new Vector2(1095, 91),
            GameSidebarHoverPopupLayout.GetTextPosition(panel, new Vector2(100, 14), 1f));
    }

    /// <summary>Keeps a popup inside a viewport whose origin is not zero.</summary>
    [Fact]
    public void PanelIsClampedToViewport()
    {
        var viewport = new Viewport(50, 30, 200, 100);
        var iconBounds = new Rectangle(70, 120, 40, 40);

        Rectangle panel = GameSidebarHoverPopupLayout.GetPanelBounds(
            new UiMetrics(viewport, 1f),
            iconBounds,
            new Vector2(100, 14));

        Assert.Equal(50, panel.Left);
        Assert.Equal(viewport.Y + viewport.Height, panel.Bottom);
    }

    /// <summary>Scales panel padding and height with the monitor DPI.</summary>
    [Fact]
    public void PanelScalesWithDisplayDpi()
    {
        var viewport = new Viewport(0, 0, 3840, 2160);
        var iconBounds = new Rectangle(3600, 240, 120, 120);

        Rectangle panel = GameSidebarHoverPopupLayout.GetPanelBounds(
            new UiMetrics(viewport, 3f),
            iconBounds,
            new Vector2(100, 14));

        Assert.Equal(330, panel.Width);
        Assert.Equal(96, panel.Height);
        Assert.Equal(iconBounds.Left, panel.Right);
    }
}
