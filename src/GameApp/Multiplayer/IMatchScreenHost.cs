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

using GameApp.Application;
using GameApp.GameScreen;
using GameApp.Networking;

namespace GameApp.Multiplayer;

/// <summary>
/// Provides the application services that the in-match screen needs but does not own.
/// </summary>
internal interface IMatchScreenHost
{
    /// <summary>Gets the active multiplayer session, or <see langword="null"/> outside a match.</summary>
    MultiplayerSession? Session
    {
        get;
    }

    /// <summary>Gets the map drag behavior confirmed in the settings dialog.</summary>
    MapDragMode MapDragMode
    {
        get;
    }

    /// <summary>Gets the minimap size confirmed in the settings dialog.</summary>
    MinimapSize MinimapSize
    {
        get;
    }

    /// <summary>Gets the frame metrics shown by the debug overlay.</summary>
    /// <returns>The metrics of the recently drawn frames.</returns>
    FramePerformanceMetrics GetPerformanceMetrics();

    /// <summary>Resets the frame metrics before the debug overlay becomes visible.</summary>
    void ResetPerformanceMetrics();

    /// <summary>Plays the confirmation sound of a valid interface selection.</summary>
    void PlayUiSelectionSound();

    /// <summary>Plays the rejection sound of a blocked interface action.</summary>
    void PlayUiRejectionSound();

    /// <summary>Opens the settings dialog above the running match.</summary>
    void OpenSettings();

    /// <summary>Leaves the match and returns to the main menu.</summary>
    void ReturnToMainMenu();

    /// <summary>
    /// Writes a save game of the running match.
    /// </summary>
    /// <remarks>
    /// The outcome reaches the player through the match screen's save status rather than a
    /// return value: saving is triggered from a menu the player is about to leave, and the
    /// confirmation has to survive that.
    /// </remarks>
    void SaveMatch();
}
