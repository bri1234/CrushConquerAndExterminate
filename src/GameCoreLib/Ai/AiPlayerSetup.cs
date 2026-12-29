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

using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Ai;

/// <summary>
/// Describes the lobby slot one computer player takes over when a match starts.
/// </summary>
/// <remarks>
/// This is everything a computer player learns before the first tick. Anything that changes
/// during the match reaches it through <see cref="AiWorldView"/> instead.
/// </remarks>
public sealed class AiPlayerSetup
{
    /// <summary>Gets the controlled player slot from one through eight.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the faction the controlled slot plays.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the playing strength selected in the lobby.</summary>
    public MultiplayerAiSkill Skill
    {
        get;
    }

    /// <summary>Gets the map start position assigned to the controlled slot.</summary>
    public StartPosition StartPosition
    {
        get;
    }

    /// <summary>Gets the start position of every participating slot, including this one.</summary>
    /// <remarks>
    /// A computer player needs somewhere to send its army before it has ever seen an enemy, and
    /// the fog-filtered world view cannot supply that. The start positions are what a human reads
    /// off the map preview in the lobby, so handing them over is not a fog bypass. Which of them
    /// belongs to an enemy is decided during the match through
    /// <see cref="AiWorldView.IsEnemy(int)"/>, because the lobby teams are not known here.
    /// </remarks>
    public IReadOnlyDictionary<int, StartPosition> StartPositions
    {
        get;
    }

    /// <summary>Gets the seed for decisions this computer player randomizes.</summary>
    /// <remarks>
    /// The seed only exists so that the same match setup produces the same computer behaviour
    /// twice. It is not a determinism requirement: computer players run on the host alone and
    /// reach the other peers as ordinary commands.
    /// </remarks>
    public int RandomSeed
    {
        get;
    }

    /// <summary>
    /// Creates the setup of one computer-controlled lobby slot.
    /// </summary>
    /// <param name="playerId">The controlled player slot from one through eight.</param>
    /// <param name="faction">The playable faction of the controlled slot.</param>
    /// <param name="skill">The playing strength selected in the lobby.</param>
    /// <param name="startPosition">The map start position assigned to the slot.</param>
    /// <param name="randomSeed">The seed for randomized decisions.</param>
    /// <param name="startPositions">
    /// The start positions of all participating slots, or <see langword="null"/> when only the
    /// controlled slot's own position is known.
    /// </param>
    public AiPlayerSetup(
        int playerId,
        GameSpriteFaction faction,
        MultiplayerAiSkill skill,
        StartPosition startPosition,
        int randomSeed,
        IReadOnlyDictionary<int, StartPosition>? startPositions = null)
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

        if (!Enum.IsDefined(skill))
        {
            throw new ArgumentOutOfRangeException(nameof(skill));
        }

        PlayerId = playerId;
        Faction = faction;
        Skill = skill;
        StartPosition = startPosition;
        RandomSeed = randomSeed;
        var positions = startPositions is null
            ? []
            : new Dictionary<int, StartPosition>(startPositions);
        positions[playerId] = startPosition;
        StartPositions = positions.AsReadOnly();
    }
}
