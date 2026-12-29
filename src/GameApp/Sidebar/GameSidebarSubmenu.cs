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

namespace GameApp.Sidebar;

/// <summary>
/// Contains the product rows and per-producer columns of one opened build category.
/// </summary>
/// <param name="Columns">
/// One column per production building, or a single column addressing the default producer.
/// </param>
/// <remarks>
/// Every column contains one cell per row, so the same product always stays on the same row
/// even when the producers have reached different upgrade levels.
/// </remarks>
internal readonly record struct GameSidebarSubmenu(
    IReadOnlyList<GameSidebarProducerColumn> Columns)
{
    /// <summary>Gets the number of product rows shared by all columns.</summary>
    internal int RowCount => Columns.Count == 0 ? 0 : Columns[0].Cells.Count;

    /// <summary>Gets whether the submenu contains no displayable product.</summary>
    internal bool IsEmpty => RowCount == 0;
}
