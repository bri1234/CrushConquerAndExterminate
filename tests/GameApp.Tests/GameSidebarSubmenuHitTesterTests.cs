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
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the shared click and hover hit testing of regular submenu products.
/// </summary>
public sealed class GameSidebarSubmenuHitTesterTests
{
    /// <summary>Returns the product, producer, and exact bounds of a populated cell.</summary>
    [Fact]
    public void PopulatedCellReturnsEntryProducerAndBounds()
    {
        var viewport = new Viewport(0, 0, 1280, 720);
        Guid producerId = Guid.NewGuid();
        GameSidebarProductEntry entry = CreateEntry(6);
        var submenu = new GameSidebarSubmenu(
            [new GameSidebarProducerColumn(producerId, 1, [entry])]);
        Rectangle expectedBounds = GameSidebarLayout.GetVisibleSubmenuTileBounds(
            new UiMetrics(viewport, 1f),
            categoryRow: 0,
            slotIndex: 0,
            columnIndex: 0,
            visibleSlotCount: 1);

        Assert.True(GameSidebarSubmenuHitTester.TryGetEntry(
            submenu,
            categoryRow: 0,
            new UiMetrics(viewport, 1f),
            expectedBounds.Center,
            out GameSidebarProductEntry actualEntry,
            out Guid? actualProducerId,
            out Rectangle actualBounds));
        Assert.Equal(entry, actualEntry);
        Assert.Equal(producerId, actualProducerId);
        Assert.Equal(expectedBounds, actualBounds);
    }

    /// <summary>Returns no product outside every visible cell.</summary>
    [Fact]
    public void PositionOutsideSubmenuReturnsNothing()
    {
        var submenu = new GameSidebarSubmenu(
            [new GameSidebarProducerColumn(Guid.NewGuid(), 1, [CreateEntry(6)])]);

        Assert.False(GameSidebarSubmenuHitTester.TryGetEntry(
            submenu,
            categoryRow: 0,
            new UiMetrics(new Viewport(0, 0, 1280, 720), 1f),
            Point.Zero,
            out _,
            out _,
            out _));
    }

    /// <summary>Creates one test entry from compiled production metadata.</summary>
    private static GameSidebarProductEntry CreateEntry(int definitionId)
    {
        ProductionDefinition definition = ProductionDefinitionCatalog.Get(definitionId);
        return new GameSidebarProductEntry(definition, definition.SidebarIconIndex);
    }
}
