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

using GameApp.GameScreen;
using GameApp.Multiplayer;
using GameApp.Sidebar;
using GameApp.UI;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the placement of the minimap and its mapping between world and minimap pixels.
/// </summary>
public sealed class MinimapLayoutTests
{
    /// <summary>Map dimensions used by the minimap fixture.</summary>
    private const int OriginalMapSizeInTiles = 110;

    /// <summary>
    /// Verifies the bitmap size of two pixels per tile without the hidden border.
    /// </summary>
    [Fact]
    public void SmallSizeMatchesTheOriginalMinimapBitmap()
    {
        var level = new GameLevel(new GameMap(OriginalMapSizeInTiles, OriginalMapSizeInTiles));

        Point size = MinimapLayout.GetContentSizeInReferencePixels(level, MinimapSize.Small);

        Assert.Equal(new Point(212, 212), size);
    }

    /// <summary>
    /// Scales the content by the selected pixels per tile, one through five.
    /// </summary>
    [Fact]
    public void ContentSizeFollowsTheSelectedPixelsPerTile()
    {
        var level = new GameLevel(new GameMap(20, 12));

        int expectedPixelsPerTile = 1;
        foreach (MinimapSize size in Enum.GetValues<MinimapSize>())
        {
            Assert.Equal(expectedPixelsPerTile, MinimapLayout.GetPixelsPerTile(size));
            Assert.Equal(
                new Point(16 * expectedPixelsPerTile, 8 * expectedPixelsPerTile),
                MinimapLayout.GetContentSizeInReferencePixels(level, size));
            expectedPixelsPerTile++;
        }
    }

    /// <summary>
    /// Places the framed panel in the lower left corner of the viewport.
    /// </summary>
    [Fact]
    public void PanelSitsInTheLowerLeftCorner()
    {
        UiMetrics metrics = CreateMetrics();
        var level = new GameLevel(new GameMap(OriginalMapSizeInTiles, OriginalMapSizeInTiles));

        Rectangle panel = MinimapLayout.GetPanelBounds(metrics, level, MinimapSize.Small);
        Rectangle content = MinimapLayout.GetContentBounds(metrics, level, MinimapSize.Small);

        Assert.Equal(
            new Rectangle(
                MinimapLayout.Margin,
                metrics.Viewport.Height - MinimapLayout.Margin - (212 + 2 * MinimapLayout.BorderThickness),
                212 + 2 * MinimapLayout.BorderThickness,
                212 + 2 * MinimapLayout.BorderThickness),
            panel);
        Assert.Equal(
            new Rectangle(
                panel.X + MinimapLayout.BorderThickness,
                panel.Y + MinimapLayout.BorderThickness,
                212,
                212),
            content);
    }

    /// <summary>
    /// Steps the size down until the panel fits into the map viewport.
    /// </summary>
    [Fact]
    public void EffectiveSizeShrinksUntilThePanelFits()
    {
        UiMetrics metrics = CreateMetrics();
        var small = new GameLevel(new GameMap(20, 20));
        var large = new GameLevel(new GameMap(200, 200));

        Assert.Equal(
            MinimapSize.Huge,
            MinimapLayout.GetEffectiveSize(metrics, small, MinimapSize.Huge));

        MinimapSize effective = MinimapLayout.GetEffectiveSize(metrics, large, MinimapSize.Huge);
        Rectangle panel = MinimapLayout.GetPanelBounds(metrics, large, effective);
        Rectangle mapViewport = GameSidebarRenderer.GetMapViewportBounds(metrics);

        Assert.True(effective < MinimapSize.Huge);
        Assert.True(panel.Width <= mapViewport.Width && panel.Height <= mapViewport.Height);
    }

    /// <summary>
    /// Draws one dot per tile, offset by the hidden border, and drops positions outside the map.
    /// </summary>
    [Fact]
    public void DotsAreSnappedToTilesAndOffsetByTheHiddenBorder()
    {
        UiMetrics metrics = CreateMetrics();
        var level = new GameLevel(new GameMap(OriginalMapSizeInTiles, OriginalMapSizeInTiles));
        Rectangle content = MinimapLayout.GetContentBounds(metrics, level, MinimapSize.Small);

        Rectangle? firstPlayableTile = MinimapLayout.GetDotBounds(
            content,
            level,
            FixedVector2.FromPixels(2 * MapTile.WidthInPixels, 2 * MapTile.HeightInPixels));
        Rectangle? insideSameTile = MinimapLayout.GetDotBounds(
            content,
            level,
            FixedVector2.FromPixels(
                2 * MapTile.WidthInPixels + MapTile.WidthInPixels - 1,
                2 * MapTile.HeightInPixels + 1));
        Rectangle? tenTilesIn = MinimapLayout.GetDotBounds(
            content,
            level,
            FixedVector2.FromPixels(12 * MapTile.WidthInPixels, 2 * MapTile.HeightInPixels));
        Rectangle? insideHiddenBorder = MinimapLayout.GetDotBounds(
            content,
            level,
            FixedVector2.FromPixels(MapTile.WidthInPixels, MapTile.HeightInPixels));

        Assert.Equal(new Rectangle(content.X, content.Y, 2, 2), firstPlayableTile);
        Assert.Equal(firstPlayableTile, insideSameTile);
        Assert.Equal(new Rectangle(content.X + 20, content.Y, 2, 2), tenTilesIn);
        Assert.Null(insideHiddenBorder);
    }

    /// <summary>
    /// Shows the camera rectangle at one minimap pixel per sixteen world pixels.
    /// </summary>
    [Fact]
    public void ViewportRectangleUsesTheSameScaleAsTheContent()
    {
        UiMetrics metrics = CreateMetrics();
        var level = new GameLevel(new GameMap(OriginalMapSizeInTiles, OriginalMapSizeInTiles));
        Rectangle content = MinimapLayout.GetContentBounds(metrics, level, MinimapSize.Small);
        Rectangle world = MultiplayerMapRules.GetVisibleWorldBounds(level);

        Rectangle rectangle = MinimapLayout.GetViewportRectangle(
            content,
            level,
            new Rectangle(world.X + 320, world.Y + 160, 1240, 720));

        Assert.Equal(
            new Rectangle(content.X + 20, content.Y + 10, 1240 / 16, 720 / 16),
            rectangle);
    }

    /// <summary>
    /// Converts a click back into the world position it points at and clamps it to the map.
    /// </summary>
    [Fact]
    public void ClicksMapBackToWorldPositionsAndAreClamped()
    {
        UiMetrics metrics = CreateMetrics();
        var level = new GameLevel(new GameMap(OriginalMapSizeInTiles, OriginalMapSizeInTiles));
        Rectangle content = MinimapLayout.GetContentBounds(metrics, level, MinimapSize.Small);
        Rectangle world = MultiplayerMapRules.GetVisibleWorldBounds(level);

        Assert.Equal(
            new Point(world.X, world.Y),
            MinimapLayout.GetWorldPosition(content, level, content.Location));
        Assert.Equal(
            new Point(world.X + 320, world.Y + 160),
            MinimapLayout.GetWorldPosition(
                content,
                level,
                new Point(content.X + 20, content.Y + 10)));
        Assert.Equal(
            new Point(world.X, world.Y),
            MinimapLayout.GetWorldPosition(
                content,
                level,
                new Point(content.X - 500, content.Y - 500)));
    }

    /// <summary>
    /// Creates unscaled metrics on the interface reference canvas.
    /// </summary>
    /// <returns>The metrics used by every layout assertion here.</returns>
    private static UiMetrics CreateMetrics() =>
        new(new Viewport(0, 0, 1280, 720), 1f);
}
