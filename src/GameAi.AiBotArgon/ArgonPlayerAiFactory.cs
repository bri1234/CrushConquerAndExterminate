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

namespace GameAi.AiBotArgon;

/// <summary>Creates the Argon computer player and offers its presets to the lobby.</summary>
public sealed class ArgonPlayerAiFactory : IPlayerAiFactory, IPlayerAiConfigurationCatalog
{
    private static readonly IReadOnlyDictionary<MultiplayerAiSkill, ArgonSkillSettings> Skills =
        AiSkillSettingsFile.Load<ArgonSkillSettings>("AiSettings/argon.json");

    /// <summary>Gets the shared, immutable settings loaded once for this bot.</summary>
    internal static ArgonSkillSettings GetSettings(MultiplayerAiSkill skill) => Skills[skill];

    /// <inheritdoc/>
    public AiSkillSettings GetSkillSettings(MultiplayerAiSkill skill) => GetSettings(skill);

    /// <summary>The stable identifier of the Argon computer-player implementation.</summary>
    public const string FactoryId = "argon";

    /// <inheritdoc/>
    public string Id => FactoryId;

    /// <inheritdoc/>
    public string DisplayName => "Argon";

    /// <inheritdoc/>
    public IReadOnlyList<PlayerAiConfiguration> Configurations => ArgonConfiguration.Configurations;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The configuration is neither a preset nor a valid priorities literal.</exception>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        ArgumentNullException.ThrowIfNull(setup);
        return new ArgonPlayerAi(setup, ArgonConfiguration.Parse(configurationId));
    }
}
