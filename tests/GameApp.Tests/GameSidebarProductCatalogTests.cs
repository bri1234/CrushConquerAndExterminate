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
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies that sidebar product entries use the live production prerequisites.
/// </summary>
public sealed class GameSidebarProductCatalogTests
{
    /// <summary>
    /// Keeps the Ashborn-only altar in the logical building list despite the shorter icon table.
    /// </summary>
    [Fact]
    public void AshbornBuildingCatalogContainsAltar()
    {
        IReadOnlyList<GameSidebarProductEntry> products = GameSidebarProductCatalog.GetProducts(
            categoryRow: 4,
            GameSpriteFaction.Ashborn);

        Assert.Equal(10, products.Count);
        GameSidebarProductEntry altar = Assert.Single(
            products,
            entry => entry.Definition.DefinitionId == 102);
        Assert.Equal(111, altar.IconIndex);
    }

    /// <summary>Pairs every Mechanoids building with its icon while retaining menu order.</summary>
    [Fact]
    public void MechanoidsBuildingCatalogUsesExtractedIconIndices()
    {
        IReadOnlyList<GameSidebarProductEntry> products = GameSidebarProductCatalog.GetProducts(
            categoryRow: 4,
            GameSpriteFaction.Mechanoids);

        Assert.Equal(
            new[]
            {
                (74, 29),
                (77, 30),
                (80, 31),
                (83, 32),
                (98, 36),
                (101, 37),
                (86, 33),
                (95, 35),
                (92, 34),
            },
            products.Select(entry => (entry.Definition.DefinitionId, entry.IconIndex)));
    }

    /// <summary>
    /// Hides infantry buttons until an operational faction barracks exists.
    /// </summary>
    [Fact]
    public void InfantryButtonsRequireOperationalBarracks()
    {
        var map = new GameMap(8, 8);
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 1000);

        Assert.Empty(GameSidebarProductCatalog.GetVisibleProducts(
            categoryRow: 0,
            GameSpriteFaction.Remnants,
            map,
            player));

        BuildingDefinition definition = BuildingDefinitionCatalog.Get(75);
        var barracks = new Building(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            player.PlayerId,
            definition.Id,
            definition.SpriteId);
        map.AddEntity(barracks);

        Assert.Equal(
            new[] { 6, 21 },
            GameSidebarProductCatalog.GetVisibleProducts(
                    categoryRow: 0,
                    GameSpriteFaction.Remnants,
                    map,
                    player)
                .Select(entry => entry.Definition.DefinitionId));

        barracks.State = StructureState.Destroying;
        Assert.Empty(GameSidebarProductCatalog.GetVisibleProducts(
            categoryRow: 0,
            GameSpriteFaction.Remnants,
            map,
            player));
    }

    /// <summary>
    /// Omits category rows that do not contain any currently buildable product.
    /// </summary>
    [Fact]
    public void VisibleCategoryRowsRequireAtLeastOneVisibleProduct()
    {
        var map = new GameMap(8, 8);
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 1000);

        Assert.Empty(GameSidebarProductCatalog.GetVisibleCategoryRows(
            GameSpriteFaction.Remnants,
            map,
            player));

        BuildingDefinition definition = BuildingDefinitionCatalog.Get(75);
        map.AddEntity(new Building(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            player.PlayerId,
            definition.Id,
            definition.SpriteId));

        Assert.Equal(
            new[] { 0 },
            GameSidebarProductCatalog.GetVisibleCategoryRows(
                GameSpriteFaction.Remnants,
                map,
                player));
    }

    /// <summary>
    /// Keeps a count-limited building visible while marking its sidebar entry unavailable.
    /// </summary>
    [Fact]
    public void BuildingAtCountLimitRemainsVisibleButDisabled()
    {
        var map = new GameMap(8, 8);
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 1000);
        AddBuilding(map, 72, player.PlayerId);
        Building recyclingBuilding = AddBuilding(map, 75, player.PlayerId);
        AddBuilding(map, 75, player.PlayerId);
        AddBuilding(map, 75, player.PlayerId);
        AddBuilding(map, 75, player.PlayerId);

        GameSidebarProductEntry blocked = Assert.Single(
            GameSidebarProductCatalog.GetVisibleProducts(
                categoryRow: 4,
                GameSpriteFaction.Remnants,
                map,
                player),
            entry => entry.Definition.DefinitionId == 75);
        Assert.False(blocked.CanStart);
        Assert.Equal(ProductionBlockReason.BuildingCountLimitReached, blocked.BlockReason);

        recyclingBuilding.State = StructureState.Recycling;
        GameSidebarProductEntry released = Assert.Single(
            GameSidebarProductCatalog.GetVisibleProducts(
                categoryRow: 4,
                GameSpriteFaction.Remnants,
                map,
                player),
            entry => entry.Definition.DefinitionId == 75);
        Assert.True(released.CanStart);
    }

    /// <summary>
    /// Creates one column per factory and shares the same product rows across all columns.
    /// </summary>
    [Fact]
    public void SubmenuCreatesOneColumnPerFactoryWithIndependentUnlocks()
    {
        var map = new GameMap(8, 8);
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 1000);
        Building firstBarracks = AddBuilding(map, 75, player.PlayerId);
        Building secondBarracks = AddBuilding(map, 75, player.PlayerId);
        secondBarracks.IncreaseUpgradeLevel(player.MaximumTechnologyLevel);

        GameSidebarSubmenu submenu = GameSidebarProductCatalog.GetSubmenu(
            categoryRow: 0,
            GameSpriteFaction.Remnants,
            map,
            player);

        Assert.Equal(2, submenu.Columns.Count);
        Assert.Equal(3, submenu.RowCount);
        Assert.Equal(
            new (Guid?, int)[] { (firstBarracks.Id, 1), (secondBarracks.Id, 2) },
            submenu.Columns.Select(column => (column.ProducerId, column.ColumnNumber)));
        foreach (GameSidebarProducerColumn column in submenu.Columns)
        {
            Assert.Equal(
                new[] { 6, 9, 21 },
                column.Cells.Select(cell => cell.Definition.DefinitionId));
        }

        GameSidebarProductEntry lockedCell = submenu.Columns[0].Cells[1];
        Assert.False(lockedCell.CanStart);
        Assert.Equal(ProductionBlockReason.ProducerUnavailable, lockedCell.BlockReason);
        Assert.True(submenu.Columns[1].Cells[1].CanStart);
        Assert.All(
            new[] { submenu.Columns[0].Cells[0], submenu.Columns[0].Cells[2] },
            cell => Assert.True(cell.CanStart));
    }

    /// <summary>
    /// Uses a single default-producer column for directly placed buildings, towers, and barriers.
    /// </summary>
    [Fact]
    public void PlacementCategoriesKeepOneDefaultProducerColumn()
    {
        var map = new GameMap(8, 8);
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 1000);
        AddBuilding(map, 72, player.PlayerId);
        AddBuilding(map, 72, player.PlayerId);

        GameSidebarSubmenu submenu = GameSidebarProductCatalog.GetSubmenu(
            categoryRow: 4,
            GameSpriteFaction.Remnants,
            map,
            player);

        GameSidebarProducerColumn column = Assert.Single(submenu.Columns);
        Assert.Null(column.ProducerId);
        Assert.Equal(0, column.ColumnNumber);
        Assert.NotEmpty(column.Cells);
    }

    /// <summary>
    /// Reports an empty submenu while no operational producer exists.
    /// </summary>
    [Fact]
    public void SubmenuWithoutProducerIsEmpty()
    {
        var map = new GameMap(8, 8);
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 1000);

        GameSidebarSubmenu submenu = GameSidebarProductCatalog.GetSubmenu(
            categoryRow: 0,
            GameSpriteFaction.Remnants,
            map,
            player);

        Assert.True(submenu.IsEmpty);
        Assert.Empty(submenu.Columns);
    }

    /// <summary>
    /// Adds one operational building for sidebar availability tests.
    /// </summary>
    private static Building AddBuilding(GameMap map, int definitionId, int ownerId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
        map.AddEntity(building);
        return building;
    }
}
