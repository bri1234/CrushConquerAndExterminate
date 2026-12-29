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

namespace GameApp.UI;

/// <summary>
/// Compares the current and previous keyboard state so callers can react to new key presses.
/// </summary>
/// <param name="current">The keyboard state of the current frame.</param>
/// <param name="previous">The keyboard state of the previous frame.</param>
internal readonly struct KeyboardEdge(KeyboardState current, KeyboardState previous)
{
    /// <summary>
    /// Determines whether a key transitioned to pressed in the current frame.
    /// </summary>
    /// <param name="key">The key to test.</param>
    /// <returns><see langword="true"/> only on a new press.</returns>
    internal bool IsNewPress(Keys key) => current.IsKeyDown(key) && !previous.IsKeyDown(key);

    /// <summary>
    /// Gets whether either Shift key is pressed.
    /// </summary>
    internal bool IsShiftDown =>
        current.IsKeyDown(Keys.LeftShift) || current.IsKeyDown(Keys.RightShift);

    /// <summary>
    /// Gets whether either Control key is pressed.
    /// </summary>
    internal bool IsControlDown =>
        current.IsKeyDown(Keys.LeftControl) || current.IsKeyDown(Keys.RightControl);

    /// <summary>
    /// Gets whether either Alt key is pressed.
    /// </summary>
    internal bool IsAltDown =>
        current.IsKeyDown(Keys.LeftAlt) || current.IsKeyDown(Keys.RightAlt);

    /// <summary>
    /// Gets whether the platform's clipboard shortcut modifier is pressed.
    /// This is Command on macOS and Ctrl elsewhere, in both cases without Alt.
    /// </summary>
    internal bool IsClipboardModifierDown
    {
        get
        {
            bool modifierDown = OperatingSystem.IsMacOS()
                ? current.IsKeyDown(Keys.LeftWindows) || current.IsKeyDown(Keys.RightWindows)
                : current.IsKeyDown(Keys.LeftControl) || current.IsKeyDown(Keys.RightControl);
            bool altDown = current.IsKeyDown(Keys.LeftAlt) || current.IsKeyDown(Keys.RightAlt);
            return modifierDown && !altDown;
        }
    }
}
