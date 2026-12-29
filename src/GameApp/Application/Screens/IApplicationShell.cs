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

namespace GameApp.Application.Screens;

/// <summary>
/// Provides the navigation operations that every application screen may trigger.
/// </summary>
internal interface IApplicationShell
{
    /// <summary>Opens the settings dialog above the current screen.</summary>
    void OpenSettings();

    /// <summary>Activates another top-level screen.</summary>
    /// <param name="screen">The screen to activate.</param>
    void Navigate(ApplicationScreen screen);

    /// <summary>Stops any multiplayer endpoint and returns to the main menu.</summary>
    void ReturnToMainMenu();

    /// <summary>
    /// Reads the save directory and shows the list of saved games.
    /// </summary>
    void OpenLoadGame();

    /// <summary>Closes the application window after a deliberate in-game exit.</summary>
    void RequestExit();
}
