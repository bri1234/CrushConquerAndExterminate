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

namespace GameAi.AiBotHelium;

/// <summary>Runs one rule-based Helium player.</summary>
public sealed class HeliumPlayerAi : IPlayerAi
{
    private readonly HeliumBrain _brain;

    /// <inheritdoc/>
    public int PlayerId { get; }

    /// <inheritdoc/>
    public AiSkillProfile Profile { get; }

    /// <summary>Creates a Helium computer player for one lobby slot.</summary>
    /// <param name="setup">The lobby slot this instance controls.</param>
    public HeliumPlayerAi(AiPlayerSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);

        PlayerId = setup.PlayerId;
        Profile = HeliumPlayerAiFactory.GetSettings(setup.Skill).ToProfile(setup.Skill);
        _brain = new HeliumBrain(AiSeed.Create(setup.RandomSeed, setup.PlayerId));
    }

    /// <summary>Gets the strategy cycle, for tests.</summary>
    internal HeliumBrain Brain => _brain;

    /// <inheritdoc/>
    public void Prepare(AiWorldView world) => _brain.Prepare(world);

    /// <inheritdoc/>
    public void Think(AiWorldView world, AiCommandIssuer commands) => _brain.Think(world, commands);
}
