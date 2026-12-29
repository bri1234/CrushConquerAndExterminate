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

using Microsoft.Xna.Framework;

namespace GameApp.Sidebar;

/// <summary>
/// Identifies the kind of sidebar icon represented by one hover target.
/// </summary>
internal enum GameSidebarHoverTargetKind
{
    /// <summary>A regular producible unit or structure.</summary>
    Product,

    /// <summary>A module in the open prototype configurator.</summary>
    PrototypeModule,

    /// <summary>A prototype design saved on one factory slot.</summary>
    PrototypeDesign,

    /// <summary>A player tile in the alliance strip.</summary>
    Alliance,

    /// <summary>The dimmed prototype button, which explains what it is waiting for.</summary>
    LockedPrototypeCategory,
    Menu,
    Configurator,
    SaveDesign,
}

/// <summary>
/// Describes one sidebar icon and the popup text shown after a stable hover.
/// </summary>
/// <param name="Kind">The kind of represented sidebar product.</param>
/// <param name="ItemId">The definition, module, or slot identifier.</param>
/// <param name="OwnerId">The owning factory for saved designs, or an empty identifier.</param>
/// <param name="Text">The complete popup text.</param>
/// <param name="IconBounds">The hovered icon bounds in screen pixels.</param>
internal readonly record struct GameSidebarHoverTarget(
    GameSidebarHoverTargetKind Kind,
    int ItemId,
    Guid OwnerId,
    string Text,
    Rectangle IconBounds,
    string? Details = null)
{
    /// <summary>
    /// Determines whether another target represents the same logical sidebar item.
    /// </summary>
    /// <param name="other">The target to compare.</param>
    /// <returns>Whether both targets identify the same item.</returns>
    internal bool HasSameIdentity(GameSidebarHoverTarget other) =>
        Kind == other.Kind && ItemId == other.ItemId && OwnerId == other.OwnerId;
}
