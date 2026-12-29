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
using GameCoreLib.Production.Prototypes;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Sidebar;

/// <summary>
/// Defines the column geometry and the fixed icons of the prototype category.
/// </summary>
/// <remarks>
/// The category shows one root column per vehicle factory. Opening a configurator adds three more
/// columns left of them: the save slots, the chassis with the support modules, and the weapons.
/// </remarks>
internal static class GameSidebarPrototypeLayout
{
    /// <summary>The permanent sidebar row of the prototype category.</summary>
    internal const int CategoryRow = GameSidebarLayout.FirstBuildCategoryRow + 2;

    /// <summary>The sidebar row the three configurator columns start on.</summary>
    internal const int ConfiguratorRow = CategoryRow + 1;

    /// <summary>The icon of the configurator button.</summary>
    internal const int ConfiguratorIconIndex = 0x38;

    /// <summary>The icon of one design save button.</summary>
    internal const int SaveIconIndex = 0x39;

    /// <summary>The number of configurator columns opened next to the root column.</summary>
    internal const int ConfiguratorColumnCount = 3;

    /// <summary>The edge length of one small support-module icon on a design slot.</summary>
    internal const int SupportModuleIconSize = 6;

    private const int OriginalTileSize = 32;
    private const int OriginalInfoWindowWidth = 100;
    private const int OriginalInfoWindowHeight = 26;
    private const int OriginalInfoWindowMargin = 4;

    /// <summary>
    /// Gets the small icon of one support module at the top of a design slot.
    /// </summary>
    /// <param name="tileBounds">The complete design-slot bounds in screen pixels.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <param name="supportModuleOffset">The module's position among the five support modules.</param>
    /// <returns>The icon bounds, right of the progress bar and above the queue counter.</returns>
    /// <remarks>
    /// Each module keeps its own position, so the same module is found in the same place on every
    /// design and a gap says that a module is missing.
    /// </remarks>
    internal static Rectangle GetSupportModuleIconBounds(
        Rectangle tileBounds,
        float displayScale,
        int supportModuleOffset)
    {
        int size = GameDisplayScale.ScalePixels(SupportModuleIconSize, displayScale);
        int margin = GameDisplayScale.ScalePixels(GameSidebarProductionBadgeLayout.Margin, displayScale);
        int firstColumn = tileBounds.Right - margin - PrototypeModuleCatalog.SupportCount * size;
        return new Rectangle(firstColumn + supportModuleOffset * size, tileBounds.Y + margin, size, size);
    }

    /// <summary>The width of the remaining-capacity window in reference pixels.</summary>
    internal const int InfoWindowWidth =
        OriginalInfoWindowWidth * GameSidebarLayout.TileSize / OriginalTileSize;

    /// <summary>The height of the remaining-capacity window in reference pixels.</summary>
    internal const int InfoWindowHeight =
        OriginalInfoWindowHeight * GameSidebarLayout.TileSize / OriginalTileSize;

    /// <summary>How far the window reaches left of the weapon column in reference pixels.</summary>
    internal const int InfoWindowMargin =
        OriginalInfoWindowMargin * GameSidebarLayout.TileSize / OriginalTileSize;

    /// <summary>
    /// Identifies the three configurator columns in the order they are opened.
    /// </summary>
    internal enum ConfiguratorColumn
    {
        /// <summary>The seven design save buttons.</summary>
        Save,

        /// <summary>The chassis and the support modules.</summary>
        ChassisAndSupport,

        /// <summary>The weapon modules.</summary>
        Weapons,
    }

    /// <summary>
    /// Gets the bounds of one tile in a factory root column.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnIndex">The zero-based column, counted from the sidebar leftwards.</param>
    /// <param name="slotIndex">The zero-based tile inside the column.</param>
    /// <returns>The tile bounds in screen coordinates.</returns>
    /// <remarks>
    /// A root column starts on the category row with the configurator button, so its design slot
    /// <c>n</c> shares the row of the save button <c>n</c> in the open configurator.
    /// </remarks>
    internal static Rectangle GetTileBounds(
        UiMetrics metrics,
        int columnIndex,
        int slotIndex) =>
        GameSidebarLayout.GetColumnTileBounds(
            metrics,
            CategoryRow,
            slotIndex,
            columnIndex);

    /// <summary>
    /// Gets the bounds of one tile in a column of the open configurator.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnIndex">The zero-based column, counted from the sidebar leftwards.</param>
    /// <param name="slotIndex">The zero-based tile inside the column.</param>
    /// <returns>The tile bounds one row below the category row in screen coordinates.</returns>
    internal static Rectangle GetConfiguratorTileBounds(
        UiMetrics metrics,
        int columnIndex,
        int slotIndex) =>
        GameSidebarLayout.GetColumnTileBounds(
            metrics,
            ConfiguratorRow,
            slotIndex,
            columnIndex);

    /// <summary>
    /// Gets the column of one open configurator area.
    /// </summary>
    /// <param name="rootColumnCount">The number of root columns left of the sidebar.</param>
    /// <param name="column">The requested configurator area.</param>
    /// <returns>The zero-based column, counted from the sidebar leftwards.</returns>
    internal static int GetConfiguratorColumnIndex(int rootColumnCount, ConfiguratorColumn column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rootColumnCount);
        if (!Enum.IsDefined(column))
        {
            throw new ArgumentOutOfRangeException(nameof(column));
        }

        return rootColumnCount + (int)column;
    }

    /// <summary>
    /// Gets the bounds of the remaining-capacity and price window.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="rootColumnCount">The number of root columns left of the sidebar.</param>
    /// <returns>The window bounds left above the weapon column in screen coordinates.</returns>
    internal static Rectangle GetInfoWindowBounds(
        UiMetrics metrics,
        int rootColumnCount)
    {
        int columnIndex = GetConfiguratorColumnIndex(rootColumnCount, ConfiguratorColumn.Weapons);
        Rectangle firstTile = GetConfiguratorTileBounds(metrics, columnIndex, slotIndex: 0);
        return new Rectangle(
            firstTile.X - metrics.ScalePixels(InfoWindowMargin),
            firstTile.Y - metrics.ScalePixels(GameSidebarLayout.TileSize),
            metrics.ScalePixels(InfoWindowWidth),
            metrics.ScalePixels(InfoWindowHeight));
    }

    /// <summary>
    /// Gets how many prototype columns fit left of the sidebar.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="columnCount">The number of columns the category wants to show.</param>
    /// <returns>The number of columns that can be drawn without leaving the viewport.</returns>
    internal static int GetVisibleColumnCount(
        UiMetrics metrics,
        int columnCount) =>
        GameSidebarLayout.GetVisibleColumnCount(metrics, columnCount);
}
