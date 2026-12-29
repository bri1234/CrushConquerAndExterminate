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
/// Represents one production building as a single column of the opened build submenu.
/// </summary>
/// <param name="ProducerId">
/// The entity identifier of the producing building, or <see langword="null"/> for a category
/// that always uses the player's default producer.
/// </param>
/// <param name="ColumnNumber">
/// The one-based column label shown in the sidebar and on the map, or zero for an unlabeled
/// default-producer column.
/// </param>
/// <param name="Cells">One entry per submenu row, in the same order as the submenu rows.</param>
internal readonly record struct GameSidebarProducerColumn(
    Guid? ProducerId,
    int ColumnNumber,
    IReadOnlyList<GameSidebarProductEntry> Cells);
