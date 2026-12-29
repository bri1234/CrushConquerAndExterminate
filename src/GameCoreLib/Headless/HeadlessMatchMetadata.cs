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
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Headless;

/// <summary>
/// Describes everything a rerun needs to reproduce one headless match.
/// </summary>
/// <remarks>
/// The record is taken when the match is created and never changes afterwards. It deliberately
/// does not carry the level itself: loading a real map stays the job of whoever started the run,
/// and <see cref="MapHash"/> is what tells two runs apart that used the same name for different
/// ground.
/// </remarks>
/// <param name="MapName">The caller-supplied level name, empty when it was not named.</param>
/// <param name="MapHash">The hash of the level the match was played on.</param>
/// <param name="RandomSeed">The seed shared by the simulation and the computer players.</param>
/// <param name="Resources">The resources every player started with.</param>
/// <param name="MaximumTechLevel">The highest technology level the match permitted.</param>
/// <param name="VictoryMode">The rule that ends the match.</param>
/// <param name="OilDeposits">The oil-source content rule.</param>
/// <param name="FogOfWarMode">The visibility rule the match was played under.</param>
/// <param name="FlowFieldsEnabled">Whether eligible group moves used shared flow fields.</param>
/// <param name="BuildingSpeedMultiplier">The construction and upgrade speed multiplier.</param>
/// <param name="StartingForce">The deterministic starting-force profile.</param>
/// <param name="Players">The participating slots ordered by player identifier.</param>
public sealed record HeadlessMatchMetadata(
    string MapName,
    ulong MapHash,
    int RandomSeed,
    int Resources,
    int MaximumTechLevel,
    MultiplayerVictoryMode VictoryMode,
    MultiplayerOilDeposits OilDeposits,
    MultiplayerFogOfWarMode FogOfWarMode,
    bool FlowFieldsEnabled,
    int BuildingSpeedMultiplier,
    HeadlessStartingForce StartingForce,
    IReadOnlyList<HeadlessPlayerMetadata> Players)
{
    /// <summary>Gets the ticks after which the match was saved and continued from the save.</summary>
    public IReadOnlyList<int> ResumeTicks { get; init; } = [];

    /// <summary>Gets finite source stocks explicitly overridden for a depletion exercise.</summary>
    public IReadOnlyDictionary<Guid, int> InitialOilContents { get; init; } = new Dictionary<Guid, int>();
}

/// <summary>
/// Describes one participating slot of a reproducible headless match.
/// </summary>
/// <param name="PlayerId">The player slot.</param>
/// <param name="Faction">The faction the slot played.</param>
/// <param name="TeamId">The alliance the slot belonged to.</param>
/// <param name="Skill">The skill profile the computer player was created with.</param>
/// <param name="StartPositionIndex">The resolved zero-based level start position.</param>
/// <param name="AiFactoryId">The computer-player factory, or <see langword="null"/> when passive.</param>
/// <param name="AiConfigurationId">The factory-specific configuration, when one was selected.</param>
public sealed record HeadlessPlayerMetadata(
    int PlayerId,
    GameSpriteFaction Faction,
    int TeamId,
    MultiplayerAiSkill Skill,
    int StartPositionIndex,
    string? AiFactoryId,
    string? AiConfigurationId);
