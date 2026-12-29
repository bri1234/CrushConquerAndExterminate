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

namespace GameApp.Networking;

/// <summary>
/// Identifies the current phase of a multiplayer connection.
/// </summary>
internal enum MultiplayerSessionPhase
{
    /// <summary>The endpoint is waiting for a connection or handshake.</summary>
    Connecting,

    /// <summary>The participants are configuring the match.</summary>
    Lobby,

    /// <summary>The deterministic match is running.</summary>
    Playing,

    /// <summary>The connection ended or encountered a fatal protocol error.</summary>
    Disconnected,
}
