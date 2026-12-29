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

using GameCoreLib.Multiplayer.Lobby;

namespace GameCoreLib.Ai;

/// <summary>
/// Creates the computer player of one play style for a single lobby slot.
/// </summary>
/// <remarks>
/// A new play style is a new factory plus one <see cref="PlayerAiCatalog.Register"/> call.
/// Nothing else in the match pipeline has to know it exists.
/// </remarks>
public interface IPlayerAiFactory
{
    /// <summary>Gets the decision and production settings for the selected lobby skill.</summary>
    AiSkillSettings GetSkillSettings(MultiplayerAiSkill skill) => AiSkillSettings.Default(skill);

    /// <summary>Gets the stable identifier used to select this play style.</summary>
    string Id
    {
        get;
    }

    /// <summary>Gets the human-readable style name shown in the user interface.</summary>
    string DisplayName
    {
        get;
    }

    /// <summary>
    /// Creates one computer player for the described lobby slot.
    /// </summary>
    /// <param name="setup">The slot the created instance controls.</param>
    /// <param name="configurationId">
    /// The optional identifier of a configuration owned and interpreted by this factory.
    /// </param>
    /// <returns>The computer player driving that slot for the whole match.</returns>
    IPlayerAi Create(AiPlayerSetup setup, string? configurationId);
}
