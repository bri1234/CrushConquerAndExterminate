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
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Headless;

/// <summary>
/// Describes one participating slot of a headless match.
/// </summary>
/// <remarks>
/// A headless match has no human input path, so every slot is either driven by a computer
/// player or stays passive. A passive slot keeps its starting force and can be defeated, which
/// makes it the opponent of choice when a single play style is measured in isolation.
/// </remarks>
public sealed class HeadlessPlayerSetup
{
    /// <summary>Gets the controlled player slot from one through eight.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the faction the slot plays.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the alliance the slot belongs to.</summary>
    public int TeamId
    {
        get;
    }

    /// <summary>Gets the playing strength the computer player uses.</summary>
    public MultiplayerAiSkill Skill
    {
        get;
    }

    /// <summary>
    /// Gets the selected computer-player implementation, or <see langword="null"/> for a passive
    /// slot that issues no commands at all.
    /// </summary>
    public PlayerAiSelection? AiSelection
    {
        get;
    }

    /// <summary>Gets whether a computer player drives this slot.</summary>
    public bool IsComputerControlled => AiSelection is not null;

    /// <summary>
    /// Creates the setup of one headless match slot.
    /// </summary>
    /// <param name="playerId">The controlled player slot from one through eight.</param>
    /// <param name="faction">The playable faction of the slot.</param>
    /// <param name="teamId">The alliance the slot belongs to.</param>
    /// <param name="skill">The playing strength of the computer player.</param>
    /// <param name="aiSelection">
    /// The selected implementation and configuration, or <see langword="null"/> for a passive slot.
    /// </param>
    public HeadlessPlayerSetup(
        int playerId,
        GameSpriteFaction faction,
        int teamId,
        MultiplayerAiSkill skill = MultiplayerAiSkill.Normal,
        PlayerAiSelection? aiSelection = null)
    {
        if ((uint)(playerId - 1) >= GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(playerId));
        }

        if (faction is not GameSpriteFaction.Remnants and
            not GameSpriteFaction.Ashborn and
            not GameSpriteFaction.Mechanoids)
        {
            throw new ArgumentOutOfRangeException(nameof(faction));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(teamId);
        if (!Enum.IsDefined(skill))
        {
            throw new ArgumentOutOfRangeException(nameof(skill));
        }

        PlayerId = playerId;
        Faction = faction;
        TeamId = teamId;
        Skill = skill;
        AiSelection = aiSelection;
    }
}
