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
/// Owns whether the minimap is unlocked and whether it is currently shown.
/// </summary>
internal sealed class GameSidebarMinimapMode
{
    /// <summary>Gets whether the player's research has unlocked the minimap.</summary>
    internal bool IsAvailable
    {
        get; private set;
    }

    /// <summary>Gets whether the minimap is currently drawn.</summary>
    internal bool IsVisible
    {
        get; private set;
    }

    /// <summary>
    /// Shows or hides the minimap, ignoring the request while it is locked.
    /// </summary>
    internal void Toggle()
    {
        if (IsAvailable)
        {
            IsVisible = !IsVisible;
        }
    }

    /// <summary>
    /// Applies the current unlock state, closing the minimap when it becomes locked.
    /// </summary>
    /// <param name="isAvailable">Whether the player's research unlocks the minimap.</param>
    internal void SetAvailable(bool isAvailable)
    {
        IsAvailable = isAvailable;
        if (!isAvailable)
        {
            IsVisible = false;
        }
    }
}
