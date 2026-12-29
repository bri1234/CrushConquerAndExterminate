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

using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer.Lobby;

/// <summary>
/// Carries the remembered configuration of one lobby slot between sessions.
/// </summary>
/// <param name="Control">Whether the slot was empty, human, or computer controlled.</param>
/// <param name="TeamId">The one-based team identifier.</param>
/// <param name="Faction">The selected faction.</param>
/// <param name="ColorIndex">The zero-based player-color index.</param>
/// <param name="StartPosition">The one-based custom start position.</param>
/// <param name="AiSelection">The optional implementation selected for an AI slot.</param>
/// <remarks>
/// Every value is optional, and every unset one falls back to what a fresh lobby would use.
/// The values come from a file somebody may have edited and from an application version that
/// may be older than this one, so a single unreadable entry has to cost that one entry rather
/// than the whole remembered lobby.
/// </remarks>
public readonly record struct MultiplayerLobbySlotDefaults(
    MultiplayerLobbyPlayerType? Control = null,
    int? TeamId = null,
    GameSpriteFaction? Faction = null,
    int? ColorIndex = null,
    int? StartPosition = null,
    PlayerAiSelection? AiSelection = null);
