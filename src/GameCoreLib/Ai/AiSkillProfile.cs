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
/// Carries one computer player's decision interval and command budget to the AI director.
/// </summary>
/// <param name="Skill">The lobby skill setting this profile belongs to.</param>
/// <param name="ThinkIntervalTicks">The number of simulation ticks between two decisions.</param>
/// <param name="CommandBudgetPerThink">The maximum number of commands one decision may issue.</param>
/// <remarks>
/// Ordinary bots create this profile from their JSON skill settings. Scripted players and tests
/// can use <see cref="FromSkill"/> for the shared default decision rates.
/// </remarks>
public readonly record struct AiSkillProfile(
    MultiplayerAiSkill Skill,
    int ThinkIntervalTicks,
    int CommandBudgetPerThink)
{
    /// <summary>
    /// Creates a default profile for scripted players and tests without bot-specific settings.
    /// </summary>
    /// <param name="skill">The skill setting selected in the lobby.</param>
    /// <returns>The decision rate and command budget of that skill.</returns>
    public static AiSkillProfile FromSkill(MultiplayerAiSkill skill) => skill switch
    {
        MultiplayerAiSkill.Minimal => new(skill, GameRules.TicksPerSecond * 2, 4),
        MultiplayerAiSkill.Low => new(skill, GameRules.TicksPerSecond * 3 / 2, 6),
        MultiplayerAiSkill.Normal => new(skill, GameRules.TicksPerSecond, 8),
        MultiplayerAiSkill.High => new(skill, GameRules.TicksPerSecond / 2, 12),
        MultiplayerAiSkill.Extreme => new(skill, GameRules.TicksPerSecond / 4, 16),
        _ => throw new ArgumentOutOfRangeException(nameof(skill)),
    };
}
