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

using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;

namespace GameHeadlessApp;

/// <summary>The match rules shared by a single run and every run of a matrix.</summary>
/// <param name="Resources">The starting resources of every player.</param>
/// <param name="MaximumTechLevel">The highest permitted technology level.</param>
/// <param name="VictoryMode">The rule that ends the match.</param>
/// <param name="OilDeposits">The oil-source content rule.</param>
/// <param name="FogOfWarMode">The visibility rule.</param>
/// <param name="FlowFieldsEnabled">Whether group moves use shared flow fields.</param>
/// <param name="ResumeTicks">The ticks after which the match is saved and continued from the save, or none.</param>
/// <param name="CombatBalancePath">The combat balance file of the match, or none for the default values.</param>
internal sealed record HeadlessMatchRules(
    int Resources = HeadlessMatchSetup.DefaultResources,
    int MaximumTechLevel = HeadlessMatchSetup.DefaultMaximumTechLevel,
    MultiplayerVictoryMode VictoryMode = MultiplayerVictoryMode.DeathMatch,
    MultiplayerOilDeposits OilDeposits = MultiplayerOilDeposits.Normal,
    MultiplayerFogOfWarMode FogOfWarMode = MultiplayerFogOfWarMode.Off,
    bool FlowFieldsEnabled = true,
    IReadOnlyList<int>? ResumeTicks = null,
    string? CombatBalancePath = null)
{
    /// <summary>Takes the rules from the command line.</summary>
    /// <param name="options">The parsed options.</param>
    /// <returns>The rules.</returns>
    internal static HeadlessMatchRules From(HeadlessCommandLineOptions options) =>
        new(options.Resources, options.MaximumTechLevel, options.VictoryMode, options.OilDeposits,
            options.FogOfWarMode, options.FlowFieldsEnabled, options.ResumeTicks, options.CombatBalancePath);
}
