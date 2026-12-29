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

using Microsoft.Xna.Framework.Input;

namespace GameApp.Sidebar;

/// <summary>
/// Identifies the visual role of one fixed sidebar button.
/// </summary>
internal enum GameSidebarMenuItemKind
{
    /// <summary>
    /// Opens the seven-slot build submenu.
    /// </summary>
    BuildCategory,

    /// <summary>
    /// Toggles the recycle interaction mode.
    /// </summary>
    Recycle,

    /// <summary>
    /// Opens the centered in-game popup menu.
    /// </summary>
    PopupMenu,

    /// <summary>
    /// Toggles the minimap in the lower left corner of the map viewport.
    /// </summary>
    Minimap,

    /// <summary>
    /// Opens the strip of players whose alliance can be changed.
    /// </summary>
    Alliances,

    /// <summary>
    /// Opens the line for writing to the other human player.
    /// </summary>
    Messages,
}

/// <summary>Defines one fixed button in the right-hand sidebar.</summary>
/// <param name="row">The zero-based row in the 15-row sidebar.</param>
/// <param name="iconIndex">The source index in the faction atlas.</param>
/// <param name="kind">The visual role and interaction behavior of the button.</param>
/// <param name="hotkey">
/// The key that presses the button, or <see cref="Keys.None"/> when the match screen answers the
/// key of this button itself.
/// </param>
internal readonly record struct GameSidebarMenuItem(
    int Row,
    int IconIndex,
    GameSidebarMenuItemKind Kind,
    Keys Hotkey = Keys.None);
