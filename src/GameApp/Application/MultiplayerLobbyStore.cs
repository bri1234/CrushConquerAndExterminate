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

using System.Text.Json;
using GameApp.Storage;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameApp.Application;

/// <summary>
/// Remembers the lobby a host last configured so the next run starts from it.
/// </summary>
/// <remarks>
/// This is deliberately not part of <see cref="GameSettingsStore"/>. The settings screen
/// rewrites its whole document from the values it edits, so a lobby kept in the same file would
/// be dropped the moment somebody applies new settings. Both files share the
/// configuration directory and nothing else.
/// </remarks>
internal sealed class MultiplayerLobbyStore
{
    private const string LobbyFileName = "lobby.json";
    private const string SinglePlayerLobbyFileName = "lobby-single-player.json";

    /// <summary>The number of selectable maximum technology levels, which start at one.</summary>
    private const int MaximumTechLevelCount = 5;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly string _filePath;

    /// <summary>
    /// Creates a lobby store for one explicit file path.
    /// </summary>
    /// <param name="filePath">The lobby JSON file path.</param>
    internal MultiplayerLobbyStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
    }

    /// <summary>
    /// Creates the default store beside the application settings.
    /// </summary>
    /// <returns>The platform-specific lobby store.</returns>
    internal static MultiplayerLobbyStore CreateDefault() =>
        new(GameSettingsStore.GetDefaultFilePath(LobbyFileName));

    /// <summary>
    /// Creates the store of the single-player lobby beside the application settings.
    /// </summary>
    /// <returns>The platform-specific lobby store.</returns>
    /// <remarks>
    /// The two lobbies are configured for different occasions, so playing alone must not replace
    /// the setup somebody keeps for hosting. A color is also only free in one of them: a hosted
    /// lobby reserves one for the client.
    /// </remarks>
    internal static MultiplayerLobbyStore CreateDefaultSinglePlayer() =>
        new(GameSettingsStore.GetDefaultFilePath(SinglePlayerLobbyFileName));

    /// <summary>Gets the file the remembered lobby lives in.</summary>
    internal string FilePath => _filePath;

    /// <summary>
    /// Reads the remembered lobby, or nothing when none can be used.
    /// </summary>
    /// <param name="slots">Receives the remembered configuration of all eight slots.</param>
    /// <param name="matchOptions">Receives the remembered match rules.</param>
    /// <returns>Whether a usable lobby was read.</returns>
    /// <remarks>
    /// A value that cannot be read falls back on its own rather than failing the file: an
    /// enumeration that gained a name, a number somebody edited by hand, and a map that no
    /// longer exists must each cost one value. Only a document that is not eight slots long is
    /// refused as a whole, because then there is no telling which slot a value belonged to.
    /// </remarks>
    internal bool TryLoad(
        out IReadOnlyList<MultiplayerLobbySlotDefaults> slots,
        out MultiplayerMatchOptions matchOptions)
    {
        slots = [];
        matchOptions = new MultiplayerMatchOptions();
        if (!File.Exists(_filePath))
        {
            return false;
        }

        using var stream = new FileStream(
            _filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.SequentialScan);
        MultiplayerLobbyDocument? document =
            JsonSerializer.Deserialize<MultiplayerLobbyDocument>(stream, JsonOptions);
        if (document?.Players is not { } players ||
            players.Count != GameRules.MaximumPlayerCount)
        {
            return false;
        }

        slots = players.Select(ReadSlot).ToArray();
        matchOptions = ReadMatchOptions(document.MatchOptions);
        return true;
    }

    /// <summary>
    /// Saves the lobby through a temporary sibling file before replacing the destination.
    /// </summary>
    /// <param name="players">The eight lobby slots in slot order.</param>
    /// <param name="matchOptions">The match rules to remember.</param>
    internal void Save(
        IReadOnlyList<MultiplayerLobbyPlayer> players,
        MultiplayerMatchOptions matchOptions)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(matchOptions);
        if (players.Count != GameRules.MaximumPlayerCount)
        {
            throw new ArgumentException(
                "A remembered lobby must contain eight slots.",
                nameof(players));
        }

        AtomicFile.Write(_filePath, stream => JsonSerializer.Serialize(
            stream,
            new MultiplayerLobbyDocument
            {
                Players = players
                    .Select(player => new MultiplayerLobbySlotDocument
                    {
                        Control = player.PlayerType.ToString(),
                        TeamId = player.TeamId,
                        Faction = player.Faction.ToString(),
                        ColorIndex = player.ColorIndex,
                        StartPosition = player.StartPosition,
                        AiFactoryId = player.AiSelection?.FactoryId,
                        AiConfigurationId = player.AiSelection?.ConfigurationId,
                    })
                    .ToArray(),
                MatchOptions = new MultiplayerMatchOptionsDocument
                {
                    Resources = matchOptions.Resources,
                    AiSkill = matchOptions.AiSkill.ToString(),
                    MaximumTechLevel = matchOptions.MaximumTechLevel,
                    BunkersEnabled = matchOptions.BunkersEnabled,
                    UnitData = matchOptions.UnitData.ToString(),
                    OilDeposits = matchOptions.OilDeposits.ToString(),
                    FogOfWar = matchOptions.FogOfWar.ToString(),
                    VictoryMode = matchOptions.VictoryMode.ToString(),
                    MapSelection = matchOptions.MapSelection,
                    StartPositions = matchOptions.StartPositions.ToString(),
                    IsPreviewMapVisible = matchOptions.IsPreviewMapVisible,
                },
            },
            JsonOptions));
    }

    /// <summary>
    /// Reads one remembered slot, leaving every unusable value unset.
    /// </summary>
    /// <param name="slot">The stored slot values.</param>
    /// <returns>The remembered slot configuration.</returns>
    private static MultiplayerLobbySlotDefaults ReadSlot(MultiplayerLobbySlotDocument? slot) =>
        slot is null
            ? new MultiplayerLobbySlotDefaults()
            : new MultiplayerLobbySlotDefaults(
                ParseEnum<MultiplayerLobbyPlayerType>(slot.Control),
                slot.TeamId,
                ParseEnum<GameSpriteFaction>(slot.Faction),
                slot.ColorIndex,
                slot.StartPosition,
                ReadAiSelection(slot));

    /// <summary>Reads one optional computer-player selection from a remembered slot.</summary>
    private static PlayerAiSelection? ReadAiSelection(MultiplayerLobbySlotDocument slot)
    {
        if (string.IsNullOrWhiteSpace(slot.AiFactoryId) ||
            slot.AiConfigurationId is not null && string.IsNullOrWhiteSpace(slot.AiConfigurationId))
        {
            return null;
        }

        return new PlayerAiSelection(slot.AiFactoryId, slot.AiConfigurationId);
    }

    /// <summary>
    /// Reads the remembered match rules, replacing every unusable value by its default.
    /// </summary>
    /// <param name="options">The stored match options, if any.</param>
    /// <returns>The remembered match rules.</returns>
    private static MultiplayerMatchOptions ReadMatchOptions(
        MultiplayerMatchOptionsDocument? options)
    {
        var defaults = new MultiplayerMatchOptions();
        if (options is null)
        {
            return defaults;
        }

        return new MultiplayerMatchOptions
        {
            Resources = options.Resources is { } resources &&
                MultiplayerMatchOptions.IsValidResources(resources)
                    ? resources
                    : defaults.Resources,
            AiSkill = ParseEnum<MultiplayerAiSkill>(options.AiSkill) ?? defaults.AiSkill,
            MaximumTechLevel = options.MaximumTechLevel is { } techLevel &&
                (uint)(techLevel - 1) < MaximumTechLevelCount
                    ? techLevel
                    : defaults.MaximumTechLevel,
            BunkersEnabled = options.BunkersEnabled ?? defaults.BunkersEnabled,
            UnitData = ParseEnum<MultiplayerUnitDataMode>(options.UnitData) ?? defaults.UnitData,
            OilDeposits = ParseEnum<MultiplayerOilDeposits>(options.OilDeposits)
                ?? defaults.OilDeposits,
            FogOfWar = ParseEnum<MultiplayerFogOfWarMode>(options.FogOfWar) ?? defaults.FogOfWar,
            VictoryMode = ParseEnum<MultiplayerVictoryMode>(options.VictoryMode)
                ?? defaults.VictoryMode,
            MapSelection = string.IsNullOrWhiteSpace(options.MapSelection)
                ? defaults.MapSelection
                : options.MapSelection,
            StartPositions = ParseEnum<MultiplayerStartPositionMode>(options.StartPositions)
                ?? defaults.StartPositions,
            IsPreviewMapVisible = options.IsPreviewMapVisible ?? defaults.IsPreviewMapVisible,
        };
    }

    /// <summary>
    /// Reads a stored enumeration name, returning nothing for one this version does not know.
    /// </summary>
    /// <typeparam name="TEnum">The enumeration to read.</typeparam>
    /// <param name="storedValue">The name read from the lobby file, if any.</param>
    /// <returns>The parsed value, or <see langword="null"/>.</returns>
    /// <remarks>
    /// Values are stored under their name rather than their number, so the file stays readable
    /// and reordering an enumeration cannot silently change what a player selected.
    /// </remarks>
    private static TEnum? ParseEnum<TEnum>(string? storedValue)
        where TEnum : struct, Enum =>
        Enum.TryParse(storedValue, ignoreCase: true, out TEnum value) && Enum.IsDefined(value)
            ? value
            : null;

    /// <summary>
    /// Represents the JSON lobby document.
    /// </summary>
    private sealed class MultiplayerLobbyDocument
    {
        /// <summary>Gets or sets the eight remembered lobby slots in slot order.</summary>
        public IReadOnlyList<MultiplayerLobbySlotDocument?>? Players
        {
            get; set;
        }

        /// <summary>Gets or sets the remembered match rules.</summary>
        public MultiplayerMatchOptionsDocument? MatchOptions
        {
            get; set;
        }
    }

    /// <summary>
    /// Represents one remembered lobby slot.
    /// </summary>
    private sealed class MultiplayerLobbySlotDocument
    {
        /// <summary>Gets or sets the name of the slot's control.</summary>
        public string? Control
        {
            get; set;
        }

        /// <summary>Gets or sets the one-based team identifier.</summary>
        public int? TeamId
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the selected faction.</summary>
        public string? Faction
        {
            get; set;
        }

        /// <summary>Gets or sets the zero-based player-color index.</summary>
        public int? ColorIndex
        {
            get; set;
        }

        /// <summary>Gets or sets the one-based custom start position.</summary>
        public int? StartPosition
        {
            get; set;
        }

        /// <summary>Gets or sets the stable identifier of the selected AI factory.</summary>
        public string? AiFactoryId
        {
            get; set;
        }

        /// <summary>Gets or sets the optional factory-owned AI configuration.</summary>
        public string? AiConfigurationId
        {
            get; set;
        }
    }

    /// <summary>
    /// Represents the remembered match rules.
    /// </summary>
    private sealed class MultiplayerMatchOptionsDocument
    {
        /// <summary>Gets or sets the starting resource amount.</summary>
        public int? Resources
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the computer-player skill.</summary>
        public string? AiSkill
        {
            get; set;
        }

        /// <summary>Gets or sets the maximum available technology level.</summary>
        public int? MaximumTechLevel
        {
            get; set;
        }

        /// <summary>Gets or sets whether bunkers are enabled.</summary>
        public bool? BunkersEnabled
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the unit-data rule set.</summary>
        public string? UnitData
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the oil-deposit amount.</summary>
        public string? OilDeposits
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the fog-of-war mode.</summary>
        public string? FogOfWar
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the victory condition.</summary>
        public string? VictoryMode
        {
            get; set;
        }

        /// <summary>Gets or sets the selected map.</summary>
        public string? MapSelection
        {
            get; set;
        }

        /// <summary>Gets or sets the name of the start-position assignment mode.</summary>
        public string? StartPositions
        {
            get; set;
        }

        /// <summary>Gets or sets whether the map preview is visible.</summary>
        public bool? IsPreviewMapVisible
        {
            get; set;
        }
    }
}
