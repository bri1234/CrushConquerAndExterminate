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

using GameCoreLib.Production;

namespace GameApp.Sidebar;

/// <summary>
/// Maps one producible definition to its faction icon in a sidebar category.
/// </summary>
/// <param name="Definition">The product represented by the button.</param>
/// <param name="IconIndex">The source index in the faction atlas.</param>
/// <param name="BlockReason">The current reason why the product cannot be selected.</param>
internal readonly record struct GameSidebarProductEntry(
    ProductionDefinition Definition,
    int IconIndex,
    ProductionBlockReason BlockReason = ProductionBlockReason.None)
{
    /// <summary>
    /// Gets whether the represented product can currently be selected.
    /// </summary>
    internal bool CanStart => BlockReason == ProductionBlockReason.None;
}
