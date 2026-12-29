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

using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameApp.Sidebar;

/// <summary>
/// Builds faction-specific sidebar product lists and removes products whose prerequisites are unmet.
/// </summary>
internal static class GameSidebarProductCatalog
{
    /// <summary>
    /// Gets every product represented by one build category before runtime unlock filtering.
    /// </summary>
    internal static IReadOnlyList<GameSidebarProductEntry> GetProducts(
        int categoryRow,
        GameSpriteFaction faction)
    {
        ProductionProductKind? productKind = categoryRow switch
        {
            0 => ProductionProductKind.Infantry,
            1 => ProductionProductKind.Vehicle,
            2 => null,
            3 => ProductionProductKind.Aircraft,
            4 => ProductionProductKind.Building,
            5 => ProductionProductKind.Tower,
            6 => ProductionProductKind.Barrier,
            _ => throw new ArgumentOutOfRangeException(nameof(categoryRow)),
        };
        if (productKind is null)
        {
            return [];
        }

        IReadOnlyList<int> icons = GameSidebarLayout.GetSubmenuIconIndices(categoryRow);
        return ProductionDefinitionCatalog.All
            .Where(definition => definition.Faction == faction && definition.Kind == productKind)
            .OrderBy(definition => GetIconOrder(icons, definition.SidebarIconIndex))
            .ThenBy(definition => definition.DefinitionId)
            .Select(definition => new GameSidebarProductEntry(
                definition,
                definition.SidebarIconIndex))
            .ToArray();
    }

    /// <summary>
    /// Gets only products whose required producer exists and has reached the unlock level.
    /// </summary>
    internal static IReadOnlyList<GameSidebarProductEntry> GetVisibleProducts(
        int categoryRow,
        GameSpriteFaction faction,
        GameMap map,
        PlayerProductionState player)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(player);
        var availabilityService = new ProductionAvailabilityService(map);
        var visibleProducts = new List<GameSidebarProductEntry>();
        foreach (GameSidebarProductEntry entry in GetProducts(categoryRow, faction))
        {
            ProductionAvailability availability = availabilityService.Evaluate(
                player,
                entry.Definition,
                producerId: null);
            if (!availability.IsVisible)
            {
                continue;
            }

            visibleProducts.Add(new GameSidebarProductEntry(
                entry.Definition,
                entry.IconIndex,
                availability.BlockReason));
        }

        return visibleProducts.ToArray();
    }

    /// <summary>
    /// Gets the complete product grid of one opened build category.
    /// </summary>
    /// <param name="categoryRow">The opened build-category row.</param>
    /// <param name="faction">The local player's faction.</param>
    /// <param name="map">The current simulation map.</param>
    /// <param name="player">The local player's production state.</param>
    /// <returns>
    /// One column per production building for unit categories, and one default-producer column
    /// for the directly placed building, tower, and barrier categories.
    /// </returns>
    internal static GameSidebarSubmenu GetSubmenu(
        int categoryRow,
        GameSpriteFaction faction,
        GameMap map,
        PlayerProductionState player)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(player);
        IReadOnlyList<GameSidebarProductEntry> rows = GetVisibleProducts(
            categoryRow,
            faction,
            map,
            player);
        if (rows.Count == 0)
        {
            return new GameSidebarSubmenu([]);
        }

        if (rows[0].Definition.RequiresPlacement)
        {
            return new GameSidebarSubmenu(
                [new GameSidebarProducerColumn(ProducerId: null, ColumnNumber: 0, rows)]);
        }

        var availabilityService = new ProductionAvailabilityService(map);
        IReadOnlyList<Building> producers = availabilityService.GetProducers(
            player,
            rows[0].Definition.ProducerDefinitionId);
        var columns = new GameSidebarProducerColumn[producers.Count];
        for (int columnIndex = 0; columnIndex < producers.Count; columnIndex++)
        {
            Building producer = producers[columnIndex];
            columns[columnIndex] = new GameSidebarProducerColumn(
                producer.Id,
                columnIndex + 1,
                rows
                    .Select(row => new GameSidebarProductEntry(
                        row.Definition,
                        row.IconIndex,
                        availabilityService.Evaluate(
                            player,
                            row.Definition,
                            producer.Id).BlockReason))
                    .ToArray());
        }

        return new GameSidebarSubmenu(columns);
    }

    /// <summary>
    /// Gets the build-category rows that currently contain at least one visible product.
    /// </summary>
    /// <remarks>
    /// The prototype row is excluded because it does not show a plain product list. Its column
    /// appears only once a vehicle factory offers a chassis and the weapons research a weapon.
    /// </remarks>
    internal static IReadOnlySet<int> GetVisibleCategoryRows(
        GameSpriteFaction faction,
        GameMap map,
        PlayerProductionState player)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(player);
        return new ProductionAvailabilityService(map)
            .GetVisibleProducts(player)
            .Where(definition =>
                definition.Faction == faction &&
                definition.Kind != ProductionProductKind.Prototype)
            .Select(definition => GetCategoryRow(definition.Kind))
            .ToHashSet();
    }

    /// <summary>
    /// Maps one product kind to its permanent sidebar category row.
    /// </summary>
    private static int GetCategoryRow(ProductionProductKind productKind) => productKind switch
    {
        ProductionProductKind.Infantry => 0,
        ProductionProductKind.Vehicle => 1,
        ProductionProductKind.Prototype => 2,
        ProductionProductKind.Aircraft => 3,
        ProductionProductKind.Building => 4,
        ProductionProductKind.Tower => 5,
        ProductionProductKind.Barrier => 6,
        _ => throw new ArgumentOutOfRangeException(nameof(productKind)),
    };

    /// <summary>Gets the display position of one product icon within its category.</summary>
    private static int GetIconOrder(IReadOnlyList<int> orderedIcons, int iconIndex)
    {
        for (int index = 0; index < orderedIcons.Count; index++)
        {
            if (orderedIcons[index] == iconIndex)
            {
                return index;
            }
        }

        return orderedIcons.Count;
    }
}
