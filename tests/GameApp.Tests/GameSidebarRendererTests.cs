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
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the resolution-scaled game-sidebar layout.
/// </summary>
public sealed class GameSidebarRendererTests
{
    /// <summary>
    /// Keeps every visible tile at the reference size and right screen edge.
    /// </summary>
    [Fact]
    public void TileBoundsUseFixedSizeAtRightScreenEdge()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        int tileSize = GameSidebarRenderer.TileSize;

        Assert.Equal(new Microsoft.Xna.Framework.Rectangle(
                viewport.Width - tileSize,
                2 * tileSize,
                tileSize,
                tileSize),
            GameSidebarRenderer.GetTileBounds(new UiMetrics(viewport, 1f), 2));
    }

    /// <summary>
    /// Covers the complete viewport with scaled tiles, clipping the final tile when needed.
    /// </summary>
    [Fact]
    public void VisibleTileCountIncludesPartialFinalTile()
    {
        var viewport = new Viewport(0, 0, 1280, 599);
        int tileSize = GameDisplayScale.ScalePixels(
            GameSidebarRenderer.TileSize,
            1f);

        Assert.Equal(
            (viewport.Height + tileSize - 1) / tileSize,
            GameSidebarRenderer.GetVisibleTileCount(new UiMetrics(viewport, 1f)));
    }

    /// <summary>
    /// Keeps the final background tile at full size so the viewport clips its lower portion.
    /// </summary>
    [Fact]
    public void FinalTileExtendsPastViewportBottom()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        int tileSize = GameSidebarRenderer.TileSize;
        int finalTileIndex = GameSidebarRenderer.GetVisibleTileCount(new UiMetrics(viewport, 1f)) - 1;

        Assert.Equal(
            new Microsoft.Xna.Framework.Rectangle(
                viewport.Width - tileSize,
                finalTileIndex * tileSize,
                tileSize,
                tileSize),
            GameSidebarRenderer.GetTileBounds(new UiMetrics(viewport, 1f), finalTileIndex));
    }

    /// <summary>
    /// Reserves exactly one configured tile width for the sidebar.
    /// </summary>
    [Fact]
    public void MapViewportSizeExcludesSidebarWidth()
    {
        Assert.Equal(
            new Microsoft.Xna.Framework.Point(
                1280 - GameSidebarRenderer.TileSize,
                720),
            GameSidebarRenderer.GetMapViewportSize(new UiMetrics(new Viewport(0, 0, 1280, 720), 1f)));
    }
}
