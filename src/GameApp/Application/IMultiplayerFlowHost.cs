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

using GameApp.Assets;

namespace GameApp.Application;

/// <summary>
/// Provides the application services that the multiplayer connection and lobby screens need.
/// </summary>
internal interface IMultiplayerFlowHost
{
    /// <summary>
    /// Publishes the loaded sprites to the match renderer and returns the asset set.
    /// </summary>
    /// <returns>The coherent asset set required to start a match.</returns>
    /// <exception cref="InvalidOperationException">The assets are not loaded.</exception>
    GameAssetSet PrepareMatchAssets();

    /// <summary>Releases the per-match state owned by the application.</summary>
    void ResetMatchState();

    /// <summary>Shows the screen that follows a successfully started session.</summary>
    /// <param name="screen">The screen to activate.</param>
    void Navigate(ApplicationScreen screen);

    /// <summary>Selects the lobby map and shows the multiplayer game screen.</summary>
    void EnterMultiplayerGame();
}
