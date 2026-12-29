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

using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameApp.Networking;

/// <summary>
/// Encodes and decodes lobby participants and Match Options in canonical field order.
/// </summary>
/// <remarks>
/// Two consumers need this exact encoding: the lobby-state network message and the save game,
/// which has to restore the same participants, colours, teams, and rules a match was started
/// with. Keeping one implementation means a lobby field can never be added to the wire and
/// forgotten in the save, or the other way round.
/// </remarks>
internal static class MultiplayerLobbyCodec
{
    /// <summary>The greatest number of characters a player name may contain.</summary>
    internal const int MaximumPlayerNameLength = 24;

    /// <summary>The greatest number of characters an AI selection identifier may contain.</summary>
    internal const int MaximumAiIdentifierLength = 128;

    /// <summary>The bounded size of a complete factory-specific behavior configuration.</summary>
    internal const int MaximumAiConfigurationLength = 16384;

    /// <summary>
    /// Writes one lobby participant in canonical field order.
    /// </summary>
    /// <param name="writer">The payload writer.</param>
    /// <param name="player">The participant to write.</param>
    internal static void WriteLobbyPlayer(
        BinaryWriter writer,
        MultiplayerLobbyPlayer player,
        bool includesAiSelection = true)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(player);
        ValidateLobbyPlayer(player, static message => new ArgumentException(message));
        writer.Write((byte)player.PlayerType);
        writer.Write((byte)player.TeamId);
        writer.Write((byte)player.StartPosition);
        writer.Write((byte)player.Faction);
        writer.Write((byte)player.ColorIndex);
        writer.Write(player.PlayerName);
        writer.Write(player.IsConnected);
        writer.Write(player.IsReady);
        if (includesAiSelection)
        {
            WriteAiSelection(writer, player.AiSelection);
        }
    }

    /// <summary>
    /// Reads and validates one lobby player in its known slot.
    /// </summary>
    /// <param name="reader">The payload reader.</param>
    /// <param name="slotId">The player's one-based slot.</param>
    /// <returns>The decoded player.</returns>
    internal static MultiplayerLobbyPlayer ReadLobbyPlayer(
        BinaryReader reader,
        int slotId,
        bool includesAiSelection = true)
    {
        ArgumentNullException.ThrowIfNull(reader);
        MultiplayerLobbyPlayerType playerType = (MultiplayerLobbyPlayerType)reader.ReadByte();
        int teamId = reader.ReadByte();
        int startPosition = reader.ReadByte();
        GameSpriteFaction faction = (GameSpriteFaction)reader.ReadByte();
        int colorIndex = reader.ReadByte();
        string playerName = reader.ReadString();
        bool isConnected = reader.ReadBoolean();
        bool isReady = reader.ReadBoolean();
        PlayerAiSelection? aiSelection = includesAiSelection
            ? ReadAiSelection(reader)
            : playerType == MultiplayerLobbyPlayerType.Ai
                ? PlayerAiSelection.LegacyDefault
                : null;
        var player = new MultiplayerLobbyPlayer(
            slotId,
            playerType,
            teamId,
            faction,
            colorIndex,
            playerName,
            isConnected,
            isReady,
            startPosition,
            aiSelection);
        ValidateLobbyPlayer(player, static message => new InvalidDataException(message));
        return player;
    }

    /// <summary>Writes an optional per-slot computer-player selection.</summary>
    private static void WriteAiSelection(BinaryWriter writer, PlayerAiSelection? selection)
    {
        writer.Write(selection is not null);
        if (selection is null)
        {
            return;
        }

        writer.Write(selection.FactoryId);
        writer.Write(selection.ConfigurationId is not null);
        if (selection.ConfigurationId is not null)
        {
            writer.Write(selection.ConfigurationId);
        }
    }

    /// <summary>Reads and validates an optional per-slot computer-player selection.</summary>
    private static PlayerAiSelection? ReadAiSelection(BinaryReader reader)
    {
        if (!reader.ReadBoolean())
        {
            return null;
        }

        string factoryId = reader.ReadString();
        string? configurationId = reader.ReadBoolean() ? reader.ReadString() : null;
        if (!IsValidAiIdentifier(factoryId) ||
            configurationId is not null && !IsValidAiConfiguration(configurationId))
        {
            throw new InvalidDataException("The lobby contains an invalid AI selection.");
        }

        return new PlayerAiSelection(factoryId, configurationId);
    }

    /// <summary>
    /// Writes the complete validated Match Options model.
    /// </summary>
    /// <param name="writer">The payload writer.</param>
    /// <param name="options">The Match Options model.</param>
    internal static void WriteMatchOptions(BinaryWriter writer, MultiplayerMatchOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(options);
        ValidateMatchOptions(options, static message => new ArgumentException(message));
        writer.Write(options.Resources);
        writer.Write((byte)options.AiSkill);
        writer.Write(options.MaximumTechLevel);
        writer.Write(options.BunkersEnabled);
        writer.Write((byte)options.UnitData);
        writer.Write((byte)options.OilDeposits);
        writer.Write((byte)options.FogOfWar);
        writer.Write((byte)options.VictoryMode);
        writer.Write(options.MapSelection);
        writer.Write((byte)options.StartPositions);
        writer.Write(options.IsPreviewMapVisible);
    }

    /// <summary>
    /// Reads and validates the complete Match Options model.
    /// </summary>
    /// <param name="reader">The payload reader.</param>
    /// <returns>The reconstructed Match Options model.</returns>
    internal static MultiplayerMatchOptions ReadMatchOptions(BinaryReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var options = new MultiplayerMatchOptions
        {
            Resources = reader.ReadInt32(),
            AiSkill = (MultiplayerAiSkill)reader.ReadByte(),
            MaximumTechLevel = reader.ReadInt32(),
            BunkersEnabled = reader.ReadBoolean(),
            UnitData = (MultiplayerUnitDataMode)reader.ReadByte(),
            OilDeposits = (MultiplayerOilDeposits)reader.ReadByte(),
            FogOfWar = (MultiplayerFogOfWarMode)reader.ReadByte(),
            VictoryMode = (MultiplayerVictoryMode)reader.ReadByte(),
            MapSelection = reader.ReadString(),
            StartPositions = (MultiplayerStartPositionMode)reader.ReadByte(),
            IsPreviewMapVisible = reader.ReadBoolean(),
        };
        ValidateMatchOptions(options, static message => new InvalidDataException(message));
        return options;
    }

    /// <summary>
    /// Determines whether a faction can be selected by a player.
    /// </summary>
    /// <param name="faction">The faction to check.</param>
    /// <returns>Whether the faction is playable.</returns>
    internal static bool IsPlayableFaction(GameSpriteFaction faction) =>
        faction is GameSpriteFaction.Remnants or GameSpriteFaction.Ashborn or GameSpriteFaction.Mechanoids;

    /// <summary>
    /// Determines whether a player name is valid for the lobby protocol and font.
    /// </summary>
    /// <param name="playerName">The player name to validate.</param>
    /// <returns><see langword="true"/> when the name contains one through 24 supported characters.</returns>
    internal static bool IsValidPlayerName(string playerName) =>
        !string.IsNullOrWhiteSpace(playerName) &&
        playerName.Length <= MaximumPlayerNameLength &&
        playerName.All(character =>
            char.IsLetterOrDigit(character) || character is ' ' or '-' or '_');

    /// <summary>
    /// Validates one canonical lobby player.
    /// </summary>
    /// <param name="player">The player to validate.</param>
    /// <param name="createException">Creates the context-specific validation exception.</param>
    internal static void ValidateLobbyPlayer(
        MultiplayerLobbyPlayer player,
        Func<string, Exception> createException)
    {
        if ((uint)(player.SlotId - 1) >= GameRules.MaximumPlayerCount ||
            !Enum.IsDefined(player.PlayerType) ||
            (uint)(player.TeamId - 1) >= GameRules.MaximumPlayerCount ||
            (uint)(player.StartPosition - 1) >= GameRules.MaximumPlayerCount ||
            !IsPlayableFaction(player.Faction) ||
            (uint)player.ColorIndex >= GameRules.PlayerColorCount ||
            (player.PlayerType == MultiplayerLobbyPlayerType.Ai) !=
                (player.AiSelection is not null) ||
            player.AiSelection is { } selection &&
                (!IsValidAiIdentifier(selection.FactoryId) ||
                    selection.ConfigurationId is not null &&
                    !IsValidAiConfiguration(selection.ConfigurationId)) ||
            (player.PlayerType == MultiplayerLobbyPlayerType.Empty
                ? player.PlayerName.Length != 0 || player.IsConnected || player.IsReady
                : !IsValidPlayerName(player.PlayerName)))
        {
            throw createException("The lobby contains invalid player options.");
        }
    }

    /// <summary>Checks a bounded complete configuration without changing the factory identifier limit.</summary>
    private static bool IsValidAiConfiguration(string identifier) =>
        !string.IsNullOrWhiteSpace(identifier) && identifier.Length <= MaximumAiConfigurationLength;

    /// <summary>Determines whether one serialized AI identifier is valid.</summary>
    private static bool IsValidAiIdentifier(string identifier) =>
        !string.IsNullOrWhiteSpace(identifier) && identifier.Length <= MaximumAiIdentifierLength;

    /// <summary>
    /// Validates values shared by Match Options serialization and deserialization.
    /// </summary>
    /// <param name="options">The Match Options model.</param>
    /// <param name="createException">Creates the context-specific validation exception.</param>
    internal static void ValidateMatchOptions(
        MultiplayerMatchOptions options,
        Func<string, Exception> createException)
    {
        if (!MultiplayerMatchOptions.IsValidResources(options.Resources) ||
            !Enum.IsDefined(options.AiSkill) ||
            options.MaximumTechLevel is < 1 or > 5 ||
            !Enum.IsDefined(options.UnitData) ||
            !Enum.IsDefined(options.OilDeposits) ||
            !Enum.IsDefined(options.FogOfWar) ||
            !Enum.IsDefined(options.VictoryMode) ||
            string.IsNullOrWhiteSpace(options.MapSelection) ||
            options.MapSelection.Length > 80 ||
            !Enum.IsDefined(options.StartPositions))
        {
            throw createException("The lobby contains invalid Match Options.");
        }
    }
}
