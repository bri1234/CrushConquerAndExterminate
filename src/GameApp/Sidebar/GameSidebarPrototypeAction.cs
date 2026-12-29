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
/// Identifies what a click in the prototype category asks the simulation to do.
/// </summary>
internal enum GameSidebarPrototypeActionKind
{
    /// <summary>Stores the assembled design on a numbered factory slot.</summary>
    SaveDesign,

    /// <summary>Queues one copy of the design saved on a slot.</summary>
    StartProduct,

    /// <summary>Removes one queued copy from the order of a saved design.</summary>
    DecreaseQuantity,
}

/// <summary>
/// Describes the deterministic command one prototype-category click requests.
/// </summary>
/// <param name="Kind">The requested action.</param>
/// <param name="FactoryId">The vehicle factory owning the addressed slot.</param>
/// <param name="DesignSlot">The zero-based design slot.</param>
/// <param name="ConfigurationWord">The design to save, or zero for the other actions.</param>
internal readonly record struct GameSidebarPrototypeAction(
    GameSidebarPrototypeActionKind Kind,
    Guid FactoryId,
    int DesignSlot,
    int ConfigurationWord = 0);
