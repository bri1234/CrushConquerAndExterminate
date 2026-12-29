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

using GameApp.Simulation;
using GameCoreLib.Multiplayer.Lobby;

namespace GameApp.Saves;

/// <summary>
/// Describes one save game without its simulation state.
/// </summary>
/// <remarks>
/// The header stands at the front of the file so that a list of saves can be built by reading a
/// few hundred bytes per file instead of restoring every complete match state.
/// </remarks>
/// <param name="SavedAtUtc">When the save was written.</param>
/// <param name="Kind">What created the save.</param>
/// <param name="Label">The player-facing name of the save.</param>
/// <param name="MapSelection">The map name the match is played on.</param>
/// <param name="CurrentTick">The simulation tick the state was taken after.</param>
/// <param name="LocalPlayerId">The slot the saving player controlled.</param>
/// <param name="HostSlot">The lobby slot of the hosting human player.</param>
/// <param name="ClientSlot">The lobby slot reserved for the joining human player.</param>
/// <param name="Players">The lobby participants of the match.</param>
/// <param name="MatchOptions">The rules the match was started with.</param>
internal sealed record GameSaveHeader(
    DateTimeOffset SavedAtUtc,
    GameSaveKind Kind,
    string Label,
    string MapSelection,
    int CurrentTick,
    int LocalPlayerId,
    int HostSlot,
    int ClientSlot,
    IReadOnlyList<MultiplayerLobbyPlayer> Players,
    MultiplayerMatchOptions MatchOptions)
{
    /// <summary>Gets the session pacing restored when the saved match resumes.</summary>
    internal SimulationSpeed Speed { get; init; } = SimulationSpeed.Normal;

    /// <summary>Gets the elapsed match time the state represents.</summary>
    internal TimeSpan MatchDuration =>
        TimeSpan.FromSeconds((double)CurrentTick / GameCoreLib.GameRules.TicksPerSecond);

    /// <summary>
    /// Gets whether a person on another machine has to rejoin before the match can continue.
    /// </summary>
    internal bool HasRemoteParticipant =>
        Players[ClientSlot - 1].PlayerType == MultiplayerLobbyPlayerType.Human;
}
