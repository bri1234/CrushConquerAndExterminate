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
using GameCoreLib.Production.Prototypes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies the column geometry of the prototype configurator.</summary>
public sealed class GameSidebarPrototypeLayoutTests
{
    private static readonly Viewport TestViewport = new(0, 0, 1280, 720);

    /// <summary>
    /// Fits all five support-module icons between the progress bar and the tile edge, above the counter.
    /// </summary>
    /// <param name="displayScale">The tested DPI scale.</param>
    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void SupportModuleIconsLeaveTheProductionBadgeFree(float displayScale)
    {
        int tileSize = GameSidebarLayout.TileSize * (int)displayScale;
        var tile = new Rectangle(100, 200, tileSize, tileSize);
        Rectangle bar = GameSidebarProductionBadgeLayout.GetProgressBarBounds(tile, displayScale);
        Rectangle counter = GameSidebarProductionBadgeLayout.GetCounterBounds(tile, displayScale);

        for (int offset = 0; offset < PrototypeModuleCatalog.SupportCount; offset++)
        {
            Rectangle icon = GameSidebarPrototypeLayout.GetSupportModuleIconBounds(tile, displayScale, offset);

            Assert.True(tile.Contains(icon));
            Assert.False(icon.Intersects(bar));
            Assert.False(icon.Intersects(counter));
        }
    }

    /// <summary>
    /// Opens the factory columns on the permanent prototype row of the sidebar.
    /// </summary>
    [Fact]
    public void RootColumnsStartOnTheCategoryRow()
    {
        int tileSize = GameSidebarLayout.TileSize;

        Assert.Equal(
            new Rectangle(
                TestViewport.Width - 2 * tileSize,
                GameSidebarPrototypeLayout.CategoryRow * tileSize,
                tileSize,
                tileSize),
            GameSidebarPrototypeLayout.GetTileBounds(Metrics(), columnIndex: 0, slotIndex: 0));
        Assert.Equal(
            new Rectangle(
                TestViewport.Width - 3 * tileSize,
                (GameSidebarPrototypeLayout.CategoryRow + 7) * tileSize,
                tileSize,
                tileSize),
            GameSidebarPrototypeLayout.GetTileBounds(Metrics(), columnIndex: 1, slotIndex: 7));
    }

    /// <summary>
    /// Opens the configurator columns one tile below the factory columns.
    /// </summary>
    [Fact]
    public void ConfiguratorColumnsStartOneRowBelowTheFactoryColumns()
    {
        UiMetrics metrics = Metrics();

        for (int slotIndex = 0; slotIndex < 7; slotIndex++)
        {
            Rectangle designSlot = GameSidebarPrototypeLayout.GetTileBounds(
                metrics,
                columnIndex: 0,
                slotIndex: slotIndex + 1);
            Rectangle saveButton = GameSidebarPrototypeLayout.GetConfiguratorTileBounds(
                metrics,
                columnIndex: 1,
                slotIndex);

            Assert.Equal(designSlot.Y, saveButton.Y);
            Assert.Equal(
                GameSidebarPrototypeLayout.ConfiguratorRow,
                GameSidebarPrototypeLayout.CategoryRow + 1);
        }
    }

    /// <summary>
    /// Places the save, module, and weapon columns left of the last factory column.
    /// </summary>
    [Fact]
    public void ConfiguratorColumnsOpenToTheLeftOfTheFactoryColumns()
    {
        UiMetrics metrics = Metrics();
        int tileSize = GameSidebarLayout.TileSize;

        Assert.Equal(2, GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
            rootColumnCount: 2,
            GameSidebarPrototypeLayout.ConfiguratorColumn.Save));
        Assert.Equal(3, GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
            rootColumnCount: 2,
            GameSidebarPrototypeLayout.ConfiguratorColumn.ChassisAndSupport));
        Assert.Equal(4, GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
            rootColumnCount: 2,
            GameSidebarPrototypeLayout.ConfiguratorColumn.Weapons));
        Assert.Equal(
            TestViewport.Width - 6 * tileSize,
            GameSidebarPrototypeLayout.GetConfiguratorTileBounds(
                metrics,
                columnIndex: 4,
                slotIndex: 0).X);
    }

    /// <summary>
    /// Anchors the capacity window left of the weapon column and one tile above it.
    /// </summary>
    [Fact]
    public void CapacityWindowSitsLeftAboveTheWeaponColumn()
    {
        UiMetrics metrics = Metrics();
        Rectangle weaponTile = GameSidebarPrototypeLayout.GetConfiguratorTileBounds(
            metrics,
            GameSidebarPrototypeLayout.GetConfiguratorColumnIndex(
                rootColumnCount: 1,
                GameSidebarPrototypeLayout.ConfiguratorColumn.Weapons),
            slotIndex: 0);

        Assert.Equal(125, GameSidebarPrototypeLayout.InfoWindowWidth);
        Assert.Equal(32, GameSidebarPrototypeLayout.InfoWindowHeight);
        Assert.Equal(5, GameSidebarPrototypeLayout.InfoWindowMargin);
        Assert.Equal(
            new Rectangle(
                weaponTile.X - GameSidebarPrototypeLayout.InfoWindowMargin,
                weaponTile.Y - GameSidebarLayout.TileSize,
                GameSidebarPrototypeLayout.InfoWindowWidth,
                GameSidebarPrototypeLayout.InfoWindowHeight),
            GameSidebarPrototypeLayout.GetInfoWindowBounds(metrics, rootColumnCount: 1));
    }

    /// <summary>
    /// Scales the whole configurator geometry with the interface scale.
    /// </summary>
    [Fact]
    public void ConfiguratorGeometryScalesWithTheInterfaceScale()
    {
        var metrics = new UiMetrics(TestViewport, 2f);
        int tileSize = 2 * GameSidebarLayout.TileSize;

        Assert.Equal(
            new Rectangle(
                TestViewport.Width - 3 * tileSize,
                GameSidebarPrototypeLayout.ConfiguratorRow * tileSize,
                tileSize,
                tileSize),
            GameSidebarPrototypeLayout.GetConfiguratorTileBounds(
                metrics,
                columnIndex: 1,
                slotIndex: 0));
        Assert.Equal(
            2 * GameSidebarPrototypeLayout.InfoWindowWidth,
            GameSidebarPrototypeLayout.GetInfoWindowBounds(metrics, rootColumnCount: 1).Width);
    }

    /// <summary>Creates unscaled metrics for the shared test viewport.</summary>
    private static UiMetrics Metrics() => new(TestViewport, 1f);
}
