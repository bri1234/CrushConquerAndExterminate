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
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Sidebar;

/// <summary>
/// Resolves visible product cells in an opened regular sidebar submenu.
/// </summary>
internal static class GameSidebarSubmenuHitTester
{
    /// <summary>
    /// Finds the visible submenu product at one screen position.
    /// </summary>
    /// <param name="submenu">The runtime-filtered submenu contents.</param>
    /// <param name="categoryRow">The opened build-category row.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The screen position to inspect.</param>
    /// <param name="entry">Receives the matching product entry.</param>
    /// <param name="producerId">Receives the producing building of the matching column.</param>
    /// <param name="bounds">Receives the matching visible icon bounds.</param>
    /// <returns>Whether one populated visible cell contains the position.</returns>
    internal static bool TryGetEntry(
        GameSidebarSubmenu submenu,
        int categoryRow,
        UiMetrics metrics,
        Point position,
        out GameSidebarProductEntry entry,
        out Guid? producerId,
        out Rectangle bounds)
    {
        int columnCount = GameSidebarLayout.GetVisibleColumnCount(
            metrics,
            submenu.Columns.Count);
        for (int columnIndex = 0; columnIndex < columnCount; columnIndex++)
        {
            GameSidebarProducerColumn column = submenu.Columns[columnIndex];
            for (int slotIndex = 0; slotIndex < column.Cells.Count; slotIndex++)
            {
                Rectangle candidateBounds = GameSidebarLayout.GetVisibleSubmenuTileBounds(
                    metrics,
                    categoryRow,
                    slotIndex,
                    columnIndex,
                    column.Cells.Count);
                if (candidateBounds.Bottom <= metrics.Viewport.Y + metrics.Viewport.Height &&
                    candidateBounds.Contains(position))
                {
                    entry = column.Cells[slotIndex];
                    producerId = column.ProducerId;
                    bounds = candidateBounds;
                    return true;
                }
            }
        }

        entry = default;
        producerId = null;
        bounds = Rectangle.Empty;
        return false;
    }
}
