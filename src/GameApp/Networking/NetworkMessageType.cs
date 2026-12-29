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
/// Identifies one message in the lockstep network protocol.
/// </summary>
internal enum NetworkMessageType : byte
{
    /// <summary>The host confirms protocol and map compatibility.</summary>
    Welcome = 1,

    /// <summary>The host publishes the canonical lobby state.</summary>
    LobbyState = 2,

    /// <summary>A client requests changes to its lobby options.</summary>
    LobbyUpdate = 3,

    /// <summary>The host starts the match with an authoritative snapshot.</summary>
    StartGame = 4,

    /// <summary>A client submits a game command to the host.</summary>
    ClientCommand = 5,

    /// <summary>The host publishes the commands assigned to one simulation tick.</summary>
    TickBatch = 6,

    /// <summary>A participant publishes a hash for one completed tick.</summary>
    StateHash = 7,

    /// <summary>A desynchronized client requests an authoritative snapshot.</summary>
    SnapshotRequest = 8,

    /// <summary>The host supplies an authoritative state snapshot.</summary>
    StateSnapshot = 9,

    /// <summary>A client requests a cyclic value change for an editable lobby participant.</summary>
    LobbySlotUpdate = 10,

    /// <summary>A client requests that the authoritative host pauses or resumes the match.</summary>
    MatchPauseRequest = 11,

    /// <summary>The host publishes the canonical match pause state.</summary>
    MatchPauseState = 12,

    /// <summary>The host publishes the session simulation speed.</summary>
    MatchSpeedState = 13,

    /// <summary>A human player writes to the other human player.</summary>
    ChatMessage = 14,
}
