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
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GameApp.Sidebar;

/// <summary>Defines the scalable geometry and icon mapping of the right-hand sidebar.</summary>
internal static class GameSidebarLayout
{
    /// <summary>The width and height of every sidebar tile in reference pixels.</summary>
    internal const int TileSize = 40;

    /// <summary>
    /// The number of fixed rows in the permanent right-hand sidebar.
    /// </summary>
    internal const int RowCount = 15;

    /// <summary>
    /// The zero-based sidebar row containing the first build category.
    /// </summary>
    internal const int FirstBuildCategoryRow = 0;

    /// <summary>
    /// The zero-based sidebar row of the alliance button.
    /// </summary>
    internal const int AllianceRow = 10;

    /// <summary>
    /// The zero-based sidebar row of the message button.
    /// </summary>
    internal const int MessageRow = 11;

    /// <summary>Width of the message line in sidebar tiles.</summary>
    private const int MessageInputTileCount = 18;

    private static readonly GameSidebarMenuItem[] Items =
    [
        new(0, 1, GameSidebarMenuItemKind.BuildCategory, Keys.I),
        new(1, 2, GameSidebarMenuItemKind.BuildCategory, Keys.V),
        new(2, 3, GameSidebarMenuItemKind.BuildCategory, Keys.C),
        new(3, 4, GameSidebarMenuItemKind.BuildCategory, Keys.P),
        new(4, 5, GameSidebarMenuItemKind.BuildCategory, Keys.B),
        new(5, 6, GameSidebarMenuItemKind.BuildCategory, Keys.T),
        new(6, 7, GameSidebarMenuItemKind.BuildCategory, Keys.W),
        new(AllianceRow, 8, GameSidebarMenuItemKind.Alliances, Keys.A),
        new(MessageRow, 9, GameSidebarMenuItemKind.Messages, Keys.M),
        new(12, 10, GameSidebarMenuItemKind.Recycle, Keys.R),
        new(13, 11, GameSidebarMenuItemKind.Minimap),
        new(14, 110, GameSidebarMenuItemKind.PopupMenu),
    ];

    private static readonly int[][] SubmenuIconIndices =
    [
        [12, 13, 14, 15, 16, 17, 18],
        [19, 20, 21, 22, 23, 24, 25, 26, 28, 27],
        [58, 59, 60, 61, 62, 63, 64],
        [109, 107, 108],
        [29, 30, 31, 32, 36, 37, 33, 35, 34],
        [38, 39, 40, 41],
        [42, 43],
    ];

    /// <summary>
    /// Gets the fixed sidebar items in their displayed top-to-bottom order.
    /// </summary>
    internal static IReadOnlyList<GameSidebarMenuItem> MenuItems => Items;

    /// <summary>
    /// Determines whether one sidebar button issues a command instead of only changing the view.
    /// </summary>
    /// <param name="kind">The button's visual role.</param>
    /// <returns>Whether the button needs the local player to take part in the match.</returns>
    /// <remarks>
    /// The minimap and the popup menu are deliberately not among them. Somebody who only
    /// watches a match still needs to look at the map and to leave it again.
    /// </remarks>
    internal static bool RequiresCommands(GameSidebarMenuItemKind kind) =>
        kind is GameSidebarMenuItemKind.BuildCategory or
            GameSidebarMenuItemKind.Recycle or
            GameSidebarMenuItemKind.Alliances;

    /// <summary>
    /// Gets the icon of one player in the alliance strip.
    /// </summary>
    /// <param name="faction">The player's faction.</param>
    /// <returns>The faction-specific icon index.</returns>
    internal static int GetAllianceIconIndex(GameSpriteFaction faction) => faction switch
    {
        GameSpriteFaction.Remnants => 98,
        GameSpriteFaction.Ashborn => 99,
        GameSpriteFaction.Mechanoids => 100,
        _ => throw new ArgumentOutOfRangeException(nameof(faction)),
    };

    /// <summary>
    /// Gets the bounds of the message line, which ends at the sidebar in the row of its button.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The line bounds in screen coordinates, narrowed to fit a small viewport.</returns>
    internal static Rectangle GetMessageInputBounds(UiMetrics metrics)
    {
        Rectangle button = GetMainTileBounds(metrics, MessageRow);
        int width = Math.Min(MessageInputTileCount * button.Width, button.X - metrics.Viewport.X);
        return new Rectangle(button.X - width, button.Y, width, button.Height);
    }

    /// <summary>
    /// Gets the icons drawn in the physical slots of one build submenu.
    /// </summary>
    /// <param name="categoryRow">The zero-based sidebar row of the selected build category.</param>
    /// <returns>The icon indices in top-to-bottom slot order.</returns>
    internal static IReadOnlyList<int> GetSubmenuIconIndices(int categoryRow)
    {
        int categoryIndex = categoryRow - FirstBuildCategoryRow;
        if ((uint)categoryIndex >= SubmenuIconIndices.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(categoryRow));
        }

        return SubmenuIconIndices[categoryIndex];
    }

    /// <summary>
    /// Gets the bounds occupied by the sidebar background.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The sidebar bounds extending to the viewport bottom in screen coordinates.</returns>
    internal static Rectangle GetSidebarBounds(UiMetrics metrics) =>
        GetSidebarBounds(metrics.Viewport, metrics.ScalePixels(TileSize));

    /// <summary>
    /// Gets the bounds of one physical sidebar-background row.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="row">The zero-based row index.</param>
    /// <returns>The full row bounds in screen coordinates.</returns>
    internal static Rectangle GetMainTileBounds(UiMetrics metrics, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);

        int tileSize = metrics.ScalePixels(TileSize);
        int y = metrics.Viewport.Y + row * tileSize;
        return new Rectangle(
            metrics.Viewport.X + metrics.Viewport.Width - tileSize,
            y,
            tileSize,
            tileSize);
    }

    /// <summary>
    /// Gets the bounds of one tile in the first build-submenu level.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="categoryRow">The selected build-category row.</param>
    /// <param name="slotIndex">The zero-based submenu slot index.</param>
    /// <returns>The submenu-tile bounds in screen coordinates.</returns>
    internal static Rectangle GetSubmenuTileBounds(
        UiMetrics metrics,
        int categoryRow,
        int slotIndex)
    {
        IReadOnlyList<int> iconIndices = GetSubmenuIconIndices(categoryRow);
        if ((uint)slotIndex >= (uint)iconIndices.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        }

        int tileSize = metrics.ScalePixels(TileSize);
        return new Rectangle(
            metrics.Viewport.X + metrics.Viewport.Width - 2 * tileSize,
            metrics.Viewport.Y + (categoryRow + slotIndex) * tileSize,
            tileSize,
            tileSize);
    }

    /// <summary>
    /// Gets the bounds of one compact runtime-filtered submenu tile.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="categoryRow">The selected build-category row.</param>
    /// <param name="slotIndex">The zero-based visible slot index.</param>
    /// <param name="columnIndex">The zero-based producer column, counted from the sidebar.</param>
    /// <param name="visibleSlotCount">The number of currently visible product slots.</param>
    /// <returns>The visible submenu-tile bounds in screen coordinates.</returns>
    internal static Rectangle GetVisibleSubmenuTileBounds(
        UiMetrics metrics,
        int categoryRow,
        int slotIndex,
        int columnIndex,
        int visibleSlotCount)
    {
        _ = GetSubmenuIconIndices(categoryRow);
        if ((uint)slotIndex >= (uint)visibleSlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        }

        return GetColumnTileBounds(metrics, categoryRow, slotIndex, columnIndex);
    }

    /// <summary>
    /// Gets the bounds of one tile in a column opened left of a build category.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="categoryRow">The opened build-category row.</param>
    /// <param name="slotIndex">The zero-based tile index inside the column.</param>
    /// <param name="columnIndex">The zero-based column, counted from the sidebar leftwards.</param>
    /// <returns>The tile bounds in screen coordinates.</returns>
    internal static Rectangle GetColumnTileBounds(
        UiMetrics metrics,
        int categoryRow,
        int slotIndex,
        int columnIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slotIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(columnIndex);
        int tileSize = metrics.ScalePixels(TileSize);
        return new Rectangle(
            metrics.Viewport.X + metrics.Viewport.Width - (2 + columnIndex) * tileSize,
            metrics.Viewport.Y + (categoryRow + slotIndex) * tileSize,
            tileSize,
            tileSize);
    }

    /// <summary>
    /// Gets how many producer columns fit left of the sidebar in the current viewport.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnCount">The number of available producer columns.</param>
    /// <returns>The number of columns that can be drawn without leaving the viewport.</returns>
    internal static int GetVisibleColumnCount(
        UiMetrics metrics,
        int columnCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(columnCount);
        int tileSize = metrics.ScalePixels(TileSize);
        return Math.Min(columnCount, Math.Max(1, metrics.Viewport.Width / tileSize - 1));
    }

    /// <summary>
    /// Gets the number of sidebar-background rows needed to reach the viewport bottom.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The number of visible sidebar rows, including a partially visible final row.</returns>
    internal static int GetVisibleRowCount(UiMetrics metrics)
    {
        int tileSize = metrics.ScalePixels(TileSize);
        return Math.Max(0, (metrics.Viewport.Height + tileSize - 1) / tileSize);
    }

    /// <summary>
    /// Creates sidebar bounds using an already calculated tile size.
    /// </summary>
    /// <param name="viewport">The complete game viewport.</param>
    /// <param name="tileSize">The positive scaled sidebar tile size.</param>
    /// <returns>The sidebar bounds in screen coordinates.</returns>
    private static Rectangle GetSidebarBounds(Viewport viewport, int tileSize) =>
        new(
            viewport.X + viewport.Width - tileSize,
            viewport.Y,
            tileSize,
            viewport.Height);

    /// <summary>
    /// Finds the fixed sidebar item at a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The screen position to inspect.</param>
    /// <param name="item">The matching menu item when one exists.</param>
    /// <returns>Whether a visible fixed sidebar item contains the position.</returns>
    internal static bool TryGetMenuItem(
        UiMetrics metrics,
        Point position,
        out GameSidebarMenuItem item)
    {
        foreach (GameSidebarMenuItem candidate in Items)
        {
            Rectangle bounds = GetMainTileBounds(metrics, candidate.Row);
            if (bounds.Bottom <= metrics.Viewport.Y + metrics.Viewport.Height && bounds.Contains(position))
            {
                item = candidate;
                return true;
            }
        }

        item = default;
        return false;
    }

    /// <summary>
    /// Determines whether a position activates the fixed popup-menu button.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The screen position to inspect.</param>
    /// <returns>Whether the visible popup-menu button contains the position.</returns>
    internal static bool IsPopupMenuButton(
        UiMetrics metrics,
        Point position) =>
        TryGetMenuItem(metrics, position, out GameSidebarMenuItem item) &&
        item.Kind == GameSidebarMenuItemKind.PopupMenu;
}
