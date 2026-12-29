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

namespace GameAi.AiBotHelium;

/// <summary>Creates the Helium computer player for the lobby and headless matches.</summary>
public sealed class HeliumPlayerAiFactory : IPlayerAiFactory
{
    private static readonly IReadOnlyDictionary<MultiplayerAiSkill, AiSkillSettings> Skills =
        AiSkillSettingsFile.Load<AiSkillSettings>("AiSettings/helium.json");

    /// <summary>Gets the shared, immutable settings loaded once for this bot.</summary>
    internal static AiSkillSettings GetSettings(MultiplayerAiSkill skill) => Skills[skill];

    /// <summary>The stable identifier of the Helium computer-player implementation.</summary>
    public const string FactoryId = "helium";

    /// <inheritdoc/>
    public string Id => FactoryId;

    /// <inheritdoc/>
    public string DisplayName => "Helium";

    /// <inheritdoc/>
    public AiSkillSettings GetSkillSettings(MultiplayerAiSkill skill) => GetSettings(skill);

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (configurationId is not null)
        {
            throw new ArgumentException("Helium has no configurations.", nameof(configurationId));
        }

        return new HeliumPlayerAi(setup);
    }
}
