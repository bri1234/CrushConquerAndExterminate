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

namespace GameApp.Application.Screens;

/// <summary>
/// Handles the input and rendering of one top-level application screen.
/// </summary>
internal interface IApplicationScreen
{
    /// <summary>Gets the screen this handler is registered for.</summary>
    ApplicationScreen Id
    {
        get;
    }

    /// <summary>Processes a left click on this screen.</summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    void ProcessLeftClick(Point mousePosition, UiMetrics metrics);

    /// <summary>Processes a right click on this screen.</summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    void ProcessRightClick(Point mousePosition, UiMetrics metrics);

    /// <summary>Draws this screen.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics);
}
