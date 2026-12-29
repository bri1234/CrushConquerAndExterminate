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

namespace GameApp.Application;

/// <summary>
/// Identifies the active top-level application screen.
/// </summary>
internal enum ApplicationScreen
{
    /// <summary>The industrial main menu.</summary>
    MainMenu,

    /// <summary>The modal application settings screen.</summary>
    Settings,

    /// <summary>The application and third-party credits screen.</summary>
    Credits,

    /// <summary>The list of saved games.</summary>
    LoadGame,

    /// <summary>The multiplayer player-name, port, and role-selection screen.</summary>
    MultiplayerSetup,

    /// <summary>The local-game search and manual join screen.</summary>
    MultiplayerJoin,

    /// <summary>The connected multiplayer lobby.</summary>
    MultiplayerLobby,

    /// <summary>The screen a restored save waits on until its participants are back.</summary>
    ResumeLobby,

    /// <summary>The deterministic multiplayer match.</summary>
    MultiplayerGame,

    /// <summary>The bot settings selected before a simulated test-arena match.</summary>
    BotArenaSetup,

    /// <summary>The development screen for static and simulated AI scenarios.</summary>
    TestArena,
}
