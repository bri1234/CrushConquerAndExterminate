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

using System.Collections.ObjectModel;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.Combat;

namespace GameCoreLib.Headless;

/// <summary>
/// Holds everything a headless match needs before its first tick.
/// </summary>
/// <remarks>
/// The rule values mirror the lobby match options, so that a headless match and a match played
/// through the user interface obey the same numbers. What the lobby resolves interactively is
/// stated directly here instead: the participating slots and their start positions.
/// </remarks>
public sealed class HeadlessMatchSetup
{
    private int _resources = DefaultResources;
    private int _maximumTechLevel = DefaultMaximumTechLevel;
    private MultiplayerVictoryMode _victoryMode = MultiplayerVictoryMode.DeathMatch;
    private MultiplayerOilDeposits _oilDeposits = MultiplayerOilDeposits.Normal;
    private MultiplayerFogOfWarMode _fogOfWarMode = MultiplayerFogOfWarMode.Off;
    private int _buildingSpeedMultiplier = 1;
    private HeadlessStartingForce _startingForce;
    private IReadOnlyDictionary<int, int>? _startPositionIndices;
    private IReadOnlyList<int> _resumeTicks = [];
    private IReadOnlyDictionary<Guid, int> _initialOilContents = new ReadOnlyDictionary<Guid, int>(new Dictionary<Guid, int>());
    private string _mapName = string.Empty;

    /// <summary>The starting resources a lobby match grants by default.</summary>
    public const int DefaultResources = 5000;

    /// <summary>The technology level a lobby match permits by default.</summary>
    public const int DefaultMaximumTechLevel = 5;

    /// <summary>Gets the level whose map and start positions the match is played on.</summary>
    public GameLevel Level
    {
        get;
    }

    /// <summary>Gets the level name recorded for a rerun, empty when the caller names none.</summary>
    /// <remarks>
    /// The name is reporting only. What a rerun compares is the level hash the metadata carries.
    /// </remarks>
    public string MapName
    {
        get => _mapName;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _mapName = value;
        }
    }

    /// <summary>Gets the participating slots ordered by player identifier.</summary>
    public IReadOnlyList<HeadlessPlayerSetup> Players
    {
        get;
    }

    /// <summary>Gets the deterministic seed shared by the simulation and the computer players.</summary>
    public int RandomSeed
    {
        get; init;
    }

    /// <summary>Gets the resources every player starts with.</summary>
    public int Resources
    {
        get => _resources;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _resources = value;
        }
    }

    /// <summary>Gets the highest technology level the match permits.</summary>
    public int MaximumTechLevel
    {
        get => _maximumTechLevel;
        init
        {
            if (value is < 1 or > UpgradeEffectResolver.MaximumUpgradeLevel)
            {
                throw new ArgumentOutOfRangeException(nameof(MaximumTechLevel));
            }

            _maximumTechLevel = value;
        }
    }

    /// <summary>Gets the rule that ends the match.</summary>
    public MultiplayerVictoryMode VictoryMode
    {
        get => _victoryMode;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(VictoryMode));
            }

            _victoryMode = value;
        }
    }

    /// <summary>Gets the oil-source content rule of the match.</summary>
    public MultiplayerOilDeposits OilDeposits
    {
        get => _oilDeposits;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(OilDeposits));
            }

            _oilDeposits = value;
        }
    }

    /// <summary>Gets explicit finite source stocks for depletion exercises, applied before starting-force deployment.</summary>
    /// <remarks>Absent entries retain the lobby setting. The host records overrides in reproduction metadata.</remarks>
    public IReadOnlyDictionary<Guid, int> InitialOilContents
    {
        get => _initialOilContents;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Any(pair => pair.Value is < 0 or > GameCoreLib.Entity.OilPatch.MaximumOilContent ||
                !Level.Map.Entities.OfType<GameCoreLib.Entity.OilPatch>().Any(source => source.Id == pair.Key)))
            {
                throw new ArgumentException("Initial oil overrides must name existing sources and valid finite stocks.", nameof(value));
            }
            _initialOilContents = new ReadOnlyDictionary<Guid, int>(new Dictionary<Guid, int>(value));
        }
    }

    /// <summary>Gets the visibility rule of the match.</summary>
    /// <remarks>
    /// The default is <see cref="MultiplayerFogOfWarMode.Off"/>, which keeps an existing run
    /// unchanged. A run that means to exercise what a player cannot see — an unexplored
    /// building site, a remembered rather than visible enemy, a route through the dark — has to
    /// select a fog mode, because none of those states exists without one.
    /// </remarks>
    public MultiplayerFogOfWarMode FogOfWarMode
    {
        get => _fogOfWarMode;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(FogOfWarMode));
            }

            _fogOfWarMode = value;
        }
    }

    /// <summary>Gets whether eligible group moves use shared flow fields.</summary>
    public bool FlowFieldsEnabled { get; init; } = true;

    /// <summary>Gets the armour and damage values of the match.</summary>
    public CombatBalance CombatBalance { get; init; } = CombatBalance.Default;

    /// <summary>Gets the building construction and upgrade speed multiplier.</summary>
    public int BuildingSpeedMultiplier
    {
        get => _buildingSpeedMultiplier;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _buildingSpeedMultiplier = value;
        }
    }

    /// <summary>Gets the deterministic force created for every player before the first tick.</summary>
    public HeadlessStartingForce StartingForce
    {
        get => _startingForce;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(StartingForce));
            }

            _startingForce = value;
        }
    }

    /// <summary>
    /// Gets the zero-based level start-position index of every player, or <see langword="null"/>
    /// to assign the start positions in ascending player order.
    /// </summary>
    public IReadOnlyDictionary<int, int>? StartPositionIndices
    {
        get => _startPositionIndices;
        init => _startPositionIndices = value is null
            ? null
            : new ReadOnlyDictionary<int, int>(new Dictionary<int, int>(value));
    }

    /// <summary>Gets the ticks after which the match is saved and continued from the save, in ascending order.</summary>
    /// <remarks>
    /// A resume does what loading a save game in the user interface does: the state is written with the
    /// save-game codec and read back onto the level's terrain, and new computer players prepare from their first
    /// view of it. Implementations of IPersistentPlayerAi restore their explicit host-only memory before preparation.
    /// </remarks>
    public IReadOnlyList<int> ResumeTicks
    {
        get => _resumeTicks;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Any(tick => tick <= 0))
            {
                throw new ArgumentOutOfRangeException(nameof(ResumeTicks));
            }

            _resumeTicks = Array.AsReadOnly(value.Distinct().Order().ToArray());
        }
    }

    /// <summary>
    /// Creates the setup of one headless match.
    /// </summary>
    /// <param name="level">The level whose map and start positions are played on.</param>
    /// <param name="players">The participating slots.</param>
    public HeadlessMatchSetup(GameLevel level, IEnumerable<HeadlessPlayerSetup> players)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(players);
        HeadlessPlayerSetup[] playerSetups = players.OrderBy(player => player.PlayerId).ToArray();
        if (playerSetups.Length < 2 || playerSetups.Length > GameRules.MaximumPlayerCount)
        {
            throw new ArgumentException(
                "A headless match requires two through eight players.",
                nameof(players));
        }

        if (playerSetups.Select(player => player.PlayerId).Distinct().Count() != playerSetups.Length)
        {
            throw new ArgumentException(
                "Every player of a headless match requires a distinct slot.",
                nameof(players));
        }

        Level = level;
        Players = Array.AsReadOnly(playerSetups);
    }

    /// <summary>
    /// Resolves the zero-based level start-position index of every participating slot.
    /// </summary>
    /// <returns>The assigned index of every player.</returns>
    internal IReadOnlyDictionary<int, int> ResolveStartPositionIndices()
    {
        int available = Level.StartPositions.Count;
        var assignments = new Dictionary<int, int>(Players.Count);
        var usedIndices = new HashSet<int>(Players.Count);
        for (int order = 0; order < Players.Count; order++)
        {
            HeadlessPlayerSetup player = Players[order];
            int index = order;
            if (StartPositionIndices is not null &&
                !StartPositionIndices.TryGetValue(player.PlayerId, out index))
            {
                throw new InvalidOperationException(
                    $"The start-position assignment does not cover player {player.PlayerId}.");
            }

            if ((uint)index >= available)
            {
                throw new InvalidOperationException(
                    $"The level provides {available} start positions, but player " +
                    $"{player.PlayerId} requires index {index}.");
            }

            if (!usedIndices.Add(index))
            {
                throw new InvalidOperationException(
                    $"Start position {index} is assigned to more than one player.");
            }

            assignments[player.PlayerId] = index;
        }

        return assignments;
    }

    /// <summary>
    /// Resolves the level start position of every participating slot.
    /// </summary>
    /// <param name="indices">The resolved start-position index of every player.</param>
    /// <returns>The assigned start position of every player.</returns>
    internal IReadOnlyDictionary<int, StartPosition> ResolveStartPositions(
        IReadOnlyDictionary<int, int> indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        IReadOnlyList<StartPosition> available = Level.StartPositions;
        return indices.ToDictionary(
            assignment => assignment.Key,
            assignment => new StartPosition
            {
                PosX = available[assignment.Value].PosX,
                PosY = available[assignment.Value].PosY,
            });
    }

    /// <summary>
    /// Records everything a rerun of this match needs.
    /// </summary>
    /// <param name="startPositionIndices">The resolved start-position index of every player.</param>
    /// <returns>The immutable reproduction metadata.</returns>
    internal HeadlessMatchMetadata CreateMetadata(
        IReadOnlyDictionary<int, int> startPositionIndices)
    {
        ArgumentNullException.ThrowIfNull(startPositionIndices);
        return new HeadlessMatchMetadata(
            MapName,
            GameLevelHasher.Compute(Level),
            RandomSeed,
            Resources,
            MaximumTechLevel,
            VictoryMode,
            OilDeposits,
            FogOfWarMode,
            FlowFieldsEnabled,
            BuildingSpeedMultiplier,
            StartingForce,
            Array.AsReadOnly(Players
                .Select(player => new HeadlessPlayerMetadata(
                    player.PlayerId,
                    player.Faction,
                    player.TeamId,
                    player.Skill,
                    startPositionIndices[player.PlayerId],
                    player.AiSelection?.FactoryId,
                    player.AiSelection?.ConfigurationId))
                .ToArray()))
        {
            ResumeTicks = ResumeTicks,
            InitialOilContents = InitialOilContents,
        };
    }
}
