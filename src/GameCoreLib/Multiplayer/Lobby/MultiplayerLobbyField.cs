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

namespace GameCoreLib.Multiplayer.Lobby;

/// <summary>
/// Identifies one cyclically editable value in a multiplayer lobby slot.
/// </summary>
public enum MultiplayerLobbyField : byte
{
    /// <summary>Whether a configurable computer slot is empty or occupied by an AI.</summary>
    Control,

    /// <summary>The participant's team identifier.</summary>
    TeamId,

    /// <summary>The participant's faction.</summary>
    Faction,

    /// <summary>The participant's player color.</summary>
    Color,

    /// <summary>The participant's custom start position.</summary>
    StartPosition,

    /// <summary>The computer player driving an AI slot.</summary>
    /// <remarks>
    /// The value is appended so that the wire representation of every older field stays stable.
    /// </remarks>
    Ai,
}
