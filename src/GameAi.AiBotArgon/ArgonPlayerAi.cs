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

namespace GameAi.AiBotArgon;

/// <summary>Represents one Argon computer player and hands each decision to its commander.</summary>
public sealed class ArgonPlayerAi : IPlayerAi, IAiStateSource
{
    private readonly GameCommander _commander;

    /// <summary>Gets the commander retained for the complete match.</summary>
    public GameCommander Commander => _commander;

    /// <inheritdoc/>
    public int PlayerId
    {
        get;
    }

    /// <inheritdoc/>
    public AiSkillProfile Profile
    {
        get;
    }

    /// <summary>Creates an Argon computer player for one lobby slot.</summary>
    /// <param name="setup">The lobby slot this instance controls.</param>
    /// <param name="configuration">The settings of this player.</param>
    /// <param name="hasFullVision">Whether the player sees the whole map regardless of the fog of war.</param>
    public ArgonPlayerAi(AiPlayerSetup setup, ArgonConfiguration configuration, bool hasFullVision = true)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(configuration);
        PlayerId = setup.PlayerId;
        Profile = ArgonPlayerAiFactory.GetSettings(setup.Skill).ToProfile(setup.Skill);
        _commander = new GameCommander(setup, configuration, hasFullVision);
    }

    /// <inheritdoc/>
    public void Prepare(AiWorldView world) => _commander.Prepare(world);

    /// <inheritdoc/>
    public void Think(AiWorldView world, AiCommandIssuer commands) => _commander.Think(world, commands);

    /// <inheritdoc/>
    public IReadOnlyList<AiStateEntry> DescribeState() => _commander.DescribeState();
}
