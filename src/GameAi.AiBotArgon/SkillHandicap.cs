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

namespace GameAi.AiBotArgon;

/// <summary>What a skill level below Extreme leaves out, so that the levels differ in strength.</summary>
/// <param name="MaximumOilRoutes">The most oil routes the strategy wants.</param>
/// <param name="MaximumUpgradeLevel">
/// The highest building level the strategy's own upgrades reach. The upgrades of the camp standard, which the opening
/// builds and the strategy rebuilds, are not limited.
/// </param>
/// <param name="MaximumArmyUnits">The army size at which the army stops growing and attacks.</param>
/// <param name="MaximumTankersPerRoute">
/// The most tankers on one oil route. At one, the opening orders no tanker beside the power station's own.
/// </param>
/// <param name="EarliestAttackTicks">The tick before which the strategy approves no attack.</param>
/// <remarks>
/// <para>
/// Extreme plays the full Argon. The decision interval and the command budget of <c>AiSkillProfile</c> alone do not
/// separate the levels: with the A10 build the map pairs won against Helium were 22, 22, 21, 23 and 22 from Minimal to
/// Extreme. Each level below gives up more than the level above it:
/// </para>
/// <list type="bullet">
/// <item><description><b>High:</b> at most two routes with two tankers each, buildings up to level 3 and an army of
/// 30.</description></item>
/// <item><description><b>Normal:</b> one route with one tanker. Argon then earns about what Helium earns (8260 instead
/// of 14766 after 20 min, Helium 7850), and it wins about as many matches as it loses.</description></item>
/// <item><description><b>Low:</b> buildings at the camp standard's level 2, an army of 15, and no attack before
/// 40 min.</description></item>
/// <item><description><b>Minimal:</b> no attack before 50 min.</description></item>
/// </list>
/// <para>
/// The tankers decide most: one tanker per route halves the income. More routes do not make up for it: a second route
/// with one tanker made Argon weaker against Helium, because its parts came before the army and the camp's defenders.
/// The level and the army limit are rarely reached with one route and one tanker before a match is decided, but the
/// late first attack is; it also gives a human player time to build up.
/// </para>
/// </remarks>
public sealed record SkillHandicap(int MaximumOilRoutes, int MaximumUpgradeLevel, int MaximumArmyUnits,
    int MaximumTankersPerRoute, int EarliestAttackTicks)
{
    /// <summary>The configured Extreme limits, with practically unlimited routes and tankers by default.</summary>
    public static SkillHandicap None => For(MultiplayerAiSkill.Extreme);

    /// <summary>Gets the handicap of a lobby skill level.</summary>
    /// <param name="skill">The skill level of the lobby slot.</param>
    /// <returns>The handicap; <see cref="None"/> at Extreme.</returns>
    public static SkillHandicap For(MultiplayerAiSkill skill) =>
        ArgonPlayerAiFactory.GetSettings(skill).ToHandicap();
}
