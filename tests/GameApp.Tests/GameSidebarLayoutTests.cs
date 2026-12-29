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

using GameApp.Multiplayer;
using GameApp.Sidebar;
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies sidebar geometry and product icon mapping.</summary>
public sealed class GameSidebarLayoutTests
{
    /// <summary>
    /// Debug matches keep exactly the letters they use for placing units and for upgrading.
    /// </summary>
    [Fact]
    public void DebugMatchesKeepOnlyTheirOwnLetters()
    {
        Keys[] kept = GameSidebarLayout.MenuItems
            .Where(item => item.Hotkey != Keys.None)
            .Where(item => MatchScreenController.IsDebugHotkey(item.Hotkey))
            .Select(item => item.Hotkey)
            .ToArray();

        Assert.Equal([Keys.I, Keys.V, Keys.B, Keys.A], kept);
    }

    /// <summary>
    /// A hotkey presses a button by its tile, so every key must lead to a distinct button.
    /// </summary>
    [Fact]
    public void HotkeysAreUnique()
    {
        Keys[] hotkeys = GameSidebarLayout.MenuItems
            .Select(item => item.Hotkey)
            .Where(key => key != Keys.None)
            .ToArray();

        Assert.Equal(10, hotkeys.Length);
        Assert.Equal(hotkeys.Length, hotkeys.Distinct().Count());
    }

    /// <summary>
    /// Keeps the fixed command positions and starts the build icons on the top row.
    /// </summary>
    [Fact]
    public void MenuItemsMatchTheOriginalSidebarTable()
    {
        GameSidebarMenuItem[] expected =
        [
            new(0, 1, GameSidebarMenuItemKind.BuildCategory, Keys.I),
            new(1, 2, GameSidebarMenuItemKind.BuildCategory, Keys.V),
            new(2, 3, GameSidebarMenuItemKind.BuildCategory, Keys.C),
            new(3, 4, GameSidebarMenuItemKind.BuildCategory, Keys.P),
            new(4, 5, GameSidebarMenuItemKind.BuildCategory, Keys.B),
            new(5, 6, GameSidebarMenuItemKind.BuildCategory, Keys.T),
            new(6, 7, GameSidebarMenuItemKind.BuildCategory, Keys.W),
            new(10, 8, GameSidebarMenuItemKind.Alliances, Keys.A),
            new(11, 9, GameSidebarMenuItemKind.Messages, Keys.M),
            new(12, 10, GameSidebarMenuItemKind.Recycle, Keys.R),
            new(13, 11, GameSidebarMenuItemKind.Minimap),
            new(14, 110, GameSidebarMenuItemKind.PopupMenu),
        ];

        Assert.Equal(15, GameSidebarLayout.RowCount);
        Assert.Equal(0, GameSidebarLayout.FirstBuildCategoryRow);
        Assert.Equal(expected, GameSidebarLayout.MenuItems);
    }

    /// <summary>
    /// Separates the buttons that command the match from those that only change the view.
    /// </summary>
    /// <remarks>
    /// This is what an observer keeps: somebody watching a match of computer players has no
    /// participant to build or recycle for, but still needs the map and the way out.
    /// </remarks>
    [Fact]
    public void OnlyBuildAndRecycleButtonsRequireCommands()
    {
        Assert.True(GameSidebarLayout.RequiresCommands(GameSidebarMenuItemKind.BuildCategory));
        Assert.True(GameSidebarLayout.RequiresCommands(GameSidebarMenuItemKind.Recycle));
        Assert.False(GameSidebarLayout.RequiresCommands(GameSidebarMenuItemKind.Minimap));
        Assert.False(GameSidebarLayout.RequiresCommands(GameSidebarMenuItemKind.PopupMenu));
        Assert.True(GameSidebarLayout.RequiresCommands(GameSidebarMenuItemKind.Alliances));
        Assert.False(GameSidebarLayout.RequiresCommands(GameSidebarMenuItemKind.Messages));
    }

    /// <summary>
    /// Places each submenu immediately left of its selected category.
    /// </summary>
    [Fact]
    public void SubmenuTilesOpenToTheLeftOfTheSelectedCategory()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        int tileSize = GameSidebarLayout.TileSize;

        Assert.Equal(
            new Rectangle(viewport.Width - 2 * tileSize, 3 * tileSize, tileSize, tileSize),
            GameSidebarLayout.GetSubmenuTileBounds(new UiMetrics(viewport, 1f), categoryRow: 3, slotIndex: 0));
        Assert.Equal(
            new Rectangle(viewport.Width - 2 * tileSize, 10 * tileSize, tileSize, tileSize),
            GameSidebarLayout.GetSubmenuTileBounds(new UiMetrics(viewport, 1f), categoryRow: 1, slotIndex: 9));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameSidebarLayout.GetSubmenuTileBounds(new UiMetrics(viewport, 1f), categoryRow: 3, slotIndex: 3));
    }

    /// <summary>
    /// Places every additional producer column one tile further left of the sidebar.
    /// </summary>
    [Fact]
    public void ProducerColumnsExtendTheSubmenuToTheLeft()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        int tileSize = GameSidebarLayout.TileSize;

        Assert.Equal(
            new Rectangle(viewport.Width - 2 * tileSize, 0 * tileSize, tileSize, tileSize),
            GameSidebarLayout.GetVisibleSubmenuTileBounds(
                new UiMetrics(viewport, 1f),
                categoryRow: 0,
                slotIndex: 0,
                columnIndex: 0,
                visibleSlotCount: 3));
        Assert.Equal(
            new Rectangle(viewport.Width - 5 * tileSize, 2 * tileSize, tileSize, tileSize),
            GameSidebarLayout.GetVisibleSubmenuTileBounds(
                new UiMetrics(viewport, 1f),
                categoryRow: 0,
                slotIndex: 2,
                columnIndex: 3,
                visibleSlotCount: 3));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameSidebarLayout.GetVisibleSubmenuTileBounds(
                new UiMetrics(viewport, 1f),
                categoryRow: 0,
                slotIndex: 0,
                columnIndex: -1,
                visibleSlotCount: 3));
    }

    /// <summary>
    /// Drops the producer columns that no longer fit left of the sidebar.
    /// </summary>
    [Fact]
    public void VisibleColumnCountIsLimitedByTheViewportWidth()
    {
        int tileSize = GameSidebarLayout.TileSize;

        Assert.Equal(
            4,
            GameSidebarLayout.GetVisibleColumnCount(
                new UiMetrics(new Viewport(0, 0, 1280, 720), 1f),
                columnCount: 4));
        Assert.Equal(
            2,
            GameSidebarLayout.GetVisibleColumnCount(
                new UiMetrics(new Viewport(0, 0, 3 * tileSize, 720), 1f),
                columnCount: 4));
        Assert.Equal(
            1,
            GameSidebarLayout.GetVisibleColumnCount(
                new UiMetrics(new Viewport(0, 0, tileSize, 720), 1f),
                columnCount: 4));
    }

    /// <summary>Uses the appropriate product icons in each build submenu.</summary>
    [Fact]
    public void SubmenuIconsMatchTheirBuildCategories()
    {
        Assert.Equal(new[] { 12, 13, 14, 15, 16, 17, 18 },
            GameSidebarLayout.GetSubmenuIconIndices(0));
        Assert.Equal(new[] { 19, 20, 21, 22, 23, 24, 25, 26, 28, 27 },
            GameSidebarLayout.GetSubmenuIconIndices(1));
        Assert.Equal(new[] { 58, 59, 60, 61, 62, 63, 64 },
            GameSidebarLayout.GetSubmenuIconIndices(2));
        Assert.Equal(new[] { 109, 107, 108 },
            GameSidebarLayout.GetSubmenuIconIndices(3));
        Assert.Equal(new[] { 29, 30, 31, 32, 36, 37, 33, 35, 34 },
            GameSidebarLayout.GetSubmenuIconIndices(4));
        Assert.Equal(new[] { 38, 39, 40, 41 },
            GameSidebarLayout.GetSubmenuIconIndices(5));
        Assert.Equal(new[] { 42, 43 },
            GameSidebarLayout.GetSubmenuIconIndices(6));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameSidebarLayout.GetSubmenuIconIndices(7));
    }

    /// <summary>
    /// Skips the three unused rows while retaining fixed command buttons below them.
    /// </summary>
    [Fact]
    public void HitTestingSkipsUnusedRows()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        int tileSize = GameSidebarLayout.TileSize;
        int sidebarCenterX = viewport.Width - tileSize / 2;

        Assert.False(GameSidebarLayout.TryGetMenuItem(
            new UiMetrics(viewport, 1f),
            new Point(sidebarCenterX, 7 * tileSize + tileSize / 2),
            out _));
        Assert.False(GameSidebarLayout.TryGetMenuItem(
            new UiMetrics(viewport, 1f),
            new Point(sidebarCenterX, 8 * tileSize + tileSize / 2),
            out _));
        Assert.True(GameSidebarLayout.TryGetMenuItem(
            new UiMetrics(viewport, 1f),
            new Point(sidebarCenterX, 10 * tileSize + tileSize / 2),
            out GameSidebarMenuItem item));
        Assert.Equal(new GameSidebarMenuItem(10, 8, GameSidebarMenuItemKind.Alliances, Keys.A), item);
    }

    /// <summary>
    /// Recognizes only the bottom fixed row as the popup-menu button.
    /// </summary>
    [Fact]
    public void BottomButtonOpensPopupMenu()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        int tileSize = GameSidebarLayout.TileSize;
        int centerX = viewport.Width - tileSize / 2;

        Assert.True(GameSidebarLayout.IsPopupMenuButton(
            new UiMetrics(viewport, 1f),
            new Point(centerX, 14 * tileSize + tileSize / 2)));
        Assert.False(GameSidebarLayout.IsPopupMenuButton(
            new UiMetrics(viewport, 1f),
            new Point(centerX, 13 * tileSize + tileSize / 2)));
    }

    /// <summary>
    /// Extends the sidebar background to the viewport bottom instead of the fixed control height.
    /// </summary>
    [Fact]
    public void SidebarBoundsExtendToViewportBottom()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        int tileSize = GameSidebarLayout.TileSize;

        Assert.Equal(
            new Rectangle(viewport.Width - tileSize, 0, tileSize, viewport.Height),
            GameSidebarLayout.GetSidebarBounds(new UiMetrics(viewport, 1f)));
    }

    /// <summary>
    /// Triples sidebar geometry only when the monitor DPI scale is three.
    /// </summary>
    [Fact]
    public void SidebarScalesWithDisplayDpi()
    {
        var viewport = new Viewport(0, 0, 3840, 2160);
        int scaledTileSize = GameSidebarLayout.TileSize * 3;

        Assert.Equal(
            new Rectangle(
                viewport.Width - scaledTileSize,
                0,
                scaledTileSize,
                viewport.Height),
            GameSidebarLayout.GetSidebarBounds(new UiMetrics(viewport, 3f)));
        Assert.Equal(
            new Rectangle(
                viewport.Width - scaledTileSize,
                4 * scaledTileSize,
                scaledTileSize,
                scaledTileSize),
            GameSidebarLayout.GetMainTileBounds(new UiMetrics(viewport, 3f), 4));
    }

    /// <summary>
    /// Keeps sidebar geometry unchanged when only the viewport dimensions change.
    /// </summary>
    [Fact]
    public void SidebarDoesNotScaleWithViewportSize()
    {
        var viewport = new Viewport(0, 0, 3840, 2160);

        Assert.Equal(
            new Rectangle(viewport.Width - GameSidebarLayout.TileSize, 0, GameSidebarLayout.TileSize, viewport.Height),
            GameSidebarLayout.GetSidebarBounds(new UiMetrics(viewport, 1f)));
    }
}
