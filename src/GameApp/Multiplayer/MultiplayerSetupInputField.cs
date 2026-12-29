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

namespace GameApp.Multiplayer;

/// <summary>
/// Identifies the currently focused multiplayer connection input field.
/// </summary>
internal enum MultiplayerSetupInputField
{
    /// <summary>No connection input field is focused.</summary>
    None,

    /// <summary>The host name or IP address field is focused.</summary>
    Host,

    /// <summary>The UDP port field is focused.</summary>
    Port,

    /// <summary>The local player-name field is focused.</summary>
    PlayerName,
}
