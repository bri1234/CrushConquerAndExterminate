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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Serializes complete deterministic gameplay and production state for hashing and desync recovery.
/// </summary>
public static class GameStateSnapshotCodec
{
    private const uint Magic = 0x33534F43;
    private const int MaximumEntityCount = 100_000;
    private const int MaximumOrderCount = 100_000;
    private const int MaximumDesignCount = 100_000;
    private const int MaximumEntityDocumentLength = 1024 * 1024;

    /// <summary>
    /// Serializes a state into canonical entity, player, and production order.
    /// </summary>
    public static byte[] Serialize(LockstepGameState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Magic);
        writer.Write(state.CurrentTick);
        writer.Write(state.RandomSeed);
        writer.Write(state.Map.WidthInTiles);
        writer.Write(state.Map.HeightInTiles);
        writer.Write(state.Map.HasHiddenBorder);
        writer.Write((byte)state.FogOfWar.Mode);
        writer.Write((byte)state.Match.VictoryMode);
        writer.Write(state.Match.IsComplete);
        writer.Write(state.Match.WinningTeamId ?? 0);

        // The balance travels with the state: a client takes the host's values from the start
        // snapshot, and a saved game keeps the values it was played with.
        state.CombatBalance.Write(writer);

        PlayerProductionState[] players = state.Production.Players.Values
            .OrderBy(player => player.PlayerId)
            .ToArray();
        writer.Write(players.Length);
        foreach (PlayerProductionState player in players)
        {
            writer.Write(player.PlayerId);
            writer.Write((byte)player.Faction);
            writer.Write(player.Resources);
            writer.Write(player.EarnedResources);
            writer.Write(player.MaximumTechnologyLevel);
            writer.Write(player.ProductionCostPercent);
            writer.Write(player.ProductionTimePercent);
            writer.Write(player.Kills);
            writer.Write(player.Losses);
            writer.Write(player.FriendlyFireKills);
            writer.Write(player.CrushedLosses);
            MultiplayerPlayerState matchPlayer = state.Match.Players[player.PlayerId];
            writer.Write((byte)matchPlayer.TeamId);
            writer.Write(matchPlayer.DeclaredAllies);
            writer.Write(matchPlayer.IsEliminated);
            writer.Write(matchPlayer.LastCommandSequence);
        }

        WriteFogOfWar(writer, state.FogOfWar, players);
        foreach (var player in players)
        {
            var known = state.DestructionKnowledge.ByPlayer.GetValueOrDefault(player.PlayerId);
            writer.Write(known?.Count ?? 0);
            foreach (Guid id in (known ?? []).Order())
            {
                writer.Write(id.ToByteArray());
            }
        }

        // Nothing is validated here. This runs on the host for every state hash, which means
        // once a second for the whole match, and a rejected state used to end the running game.
        // A live state is produced by the simulation itself and not read from an untrusted file,
        // so an inconsistency is repaired by EntityReferenceSanitizer at the end of each tick
        // rather than turned into an abort. Strict validation stays where it belongs, on the
        // level-archive path that reads foreign data.
        GameEntity[] entities = state.Map.Entities.OrderBy(entity => entity.Id).ToArray();
        writer.Write(entities.Length);
        foreach (GameEntity entity in entities)
        {
            EntityDocument document = GameLevelArchiveData.CreateEntityDocument(entity);
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(document, GameLevelArchiveData.JsonOptions);
            writer.Write(json.Length);
            writer.Write(json);
        }

        MobileEntity[] groupedUnits = entities
            .OfType<MobileEntity>()
            .Where(unit => unit.MovementGroupId != 0)
            .ToArray();
        writer.Write(groupedUnits.Length);
        foreach (MobileEntity unit in groupedUnits)
        {
            writer.Write(unit.Id.ToByteArray());
            writer.Write(unit.MovementGroupId);
        }

        writer.Write(state.Production.BuildingSpeedMultiplier);
        writer.Write(state.DebugMode);
        writer.Write(state.FlowFieldsEnabled);
        writer.Write(state.Production.ProductionStepAccumulator);
        ProductionOrder[] orders = state.Production.Orders.OrderBy(order => order.Id).ToArray();
        writer.Write(orders.Length);
        foreach (ProductionOrder order in orders)
        {
            WriteOrder(writer, order);
        }

        (Guid FactoryEntityId, PrototypeDesign Design)[] designs = state.Production.PrototypeDesigns
            .Factories
            .SelectMany(
                factoryEntityId => state.Production.PrototypeDesigns.GetDesigns(factoryEntityId),
                (factoryEntityId, design) => (factoryEntityId, design))
            .ToArray();
        writer.Write(designs.Length);
        foreach ((Guid factoryEntityId, PrototypeDesign design) in designs)
        {
            writer.Write(factoryEntityId.ToByteArray());
            writer.Write(design.SlotIndex);
            writer.Write((int)design.ConfigurationWord);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Reconstructs and validates a complete canonical gameplay snapshot.
    /// </summary>
    /// <param name="snapshot">The canonical snapshot bytes.</param>
    /// <returns>The restored deterministic state.</returns>
    public static LockstepGameState Deserialize(ReadOnlySpan<byte> snapshot)
    {
        try
        {
            using var stream = new MemoryStream(snapshot.ToArray(), writable: false);
            using var reader = new BinaryReader(stream);
            if (reader.ReadUInt32() != Magic)
            {
                throw new InvalidDataException("The game state snapshot identifier is invalid.");
            }

            int currentTick = reader.ReadInt32();
            int randomSeed = reader.ReadInt32();
            int widthInTiles = reader.ReadInt32();
            int heightInTiles = reader.ReadInt32();
            bool hasHiddenBorder = reader.ReadBoolean();
            var fogOfWarMode = (MultiplayerFogOfWarMode)reader.ReadByte();
            var victoryMode = (MultiplayerVictoryMode)reader.ReadByte();
            bool isComplete = reader.ReadBoolean();
            int winningTeamValue = reader.ReadInt32();
            int? winningTeamId = winningTeamValue == 0 ? null : winningTeamValue;
            CombatBalance combatBalance = CombatBalance.Read(reader);
            if (currentTick < 0 || widthInTiles <= 0 || heightInTiles <= 0)
            {
                throw new InvalidDataException("The game state snapshot header is invalid.");
            }

            if (!Enum.IsDefined(fogOfWarMode) || !Enum.IsDefined(victoryMode))
            {
                throw new InvalidDataException("The game state snapshot match mode is invalid.");
            }

            (PlayerProductionState[] players, MultiplayerPlayerState[] matchPlayers) = ReadPlayers(reader);
            var match = new MultiplayerMatchState(
                matchPlayers,
                victoryMode,
                isComplete,
                winningTeamId);
            FogOfWarState fogOfWar = ReadFogOfWar(
                reader,
                fogOfWarMode,
                widthInTiles,
                heightInTiles,
                players);
            var map = new GameMap(widthInTiles, heightInTiles) { HasHiddenBorder = hasHiddenBorder };
            var destroyed = new Dictionary<int, HashSet<Guid>>();
            foreach (var player in players)
            {
                int count = reader.ReadInt32();
                if (count < 0 || count > (stream.Length - stream.Position) / 16)
                {
                    throw new InvalidDataException("Invalid destruction knowledge count.");
                }

                var known = new HashSet<Guid>();
                for (int index = 0; index < count; index++)
                {
                    if (!known.Add(new Guid(reader.ReadBytes(16))))
                    {
                        throw new InvalidDataException("Duplicate destroyed entity identifier.");
                    }
                }

                destroyed[player.PlayerId] = known;
            }

            // The seed has to be known before entities arrive: an entity whose stream the
            // snapshot does not carry is seeded from it while it is added.
            map.AssignRandomSeed(randomSeed);
            int entityCount = reader.ReadInt32();
            if ((uint)entityCount > MaximumEntityCount)
            {
                throw new InvalidDataException("The game state snapshot entity count is invalid.");
            }

            for (int index = 0; index < entityCount; index++)
            {
                int jsonLength = reader.ReadInt32();
                if (jsonLength <= 0 || jsonLength > MaximumEntityDocumentLength)
                {
                    throw new InvalidDataException("A snapshot entity document has an invalid size.");
                }

                byte[] json = reader.ReadBytes(jsonLength);
                if (json.Length != jsonLength)
                {
                    throw new InvalidDataException("A snapshot entity document is incomplete.");
                }

                EntityDocument document = JsonSerializer.Deserialize<EntityDocument>(
                    json,
                    GameLevelArchiveData.JsonOptions)
                    ?? throw new InvalidDataException("A snapshot entity document is empty.");
                map.AddEntity(GameLevelArchiveData.CreateEntity(document));
            }

            // A snapshot is authoritative, and a client that rejects it has no way back into the
            // match. A reference the host already dropped is therefore repaired instead of
            // refused; the structural checks above still reject genuinely corrupt payloads.
            EntityReferenceSanitizer.Sanitize(map);
            WeaponsBuildingLevel.ValidateUnique(map);

            RestoreMovementGroups(reader, map, entityCount);

            int buildingSpeedMultiplier = reader.ReadInt32();
            bool debugMode = reader.ReadBoolean();
            bool flowFieldsEnabled = reader.ReadBoolean();
            int productionStepAccumulator = reader.ReadInt32();
            int orderCount = reader.ReadInt32();
            if ((uint)orderCount > MaximumOrderCount)
            {
                throw new InvalidDataException("The game state snapshot order count is invalid.");
            }

            var orders = new List<ProductionOrder>(orderCount);
            for (int index = 0; index < orderCount; index++)
            {
                orders.Add(ReadOrder(reader));
            }

            int designCount = reader.ReadInt32();
            if ((uint)designCount > MaximumDesignCount)
            {
                throw new InvalidDataException("The game state snapshot design count is invalid.");
            }

            var designs = new List<(Guid FactoryEntityId, int SlotIndex, PrototypeConfiguration Configuration)>(
                designCount);
            for (int index = 0; index < designCount; index++)
            {
                designs.Add(ReadDesign(reader));
            }

            if (stream.Position != stream.Length)
            {
                throw new InvalidDataException("The game state snapshot contains trailing data.");
            }

            var restored = LockstepGameState.Restore(
                currentTick,
                randomSeed,
                map,
                players,
                match,
                buildingSpeedMultiplier,
                productionStepAccumulator,
                orders,
                designs,
                debugMode,
                flowFieldsEnabled,
                fogOfWar,
                combatBalance);
            foreach (var entry in destroyed)
            {
                restored.DestructionKnowledge.ByPlayer[entry.Key] = entry.Value;
            }

            return restored;
        }
        catch (Exception exception) when (
            exception is EndOfStreamException or JsonException or ArgumentException or
                ArgumentOutOfRangeException or InvalidOperationException or OverflowException)
        {
            throw new InvalidDataException("The game state snapshot is invalid or incomplete.", exception);
        }
    }

    /// <summary>
    /// Writes persistent explored terrain for every player in canonical identifier order.
    /// </summary>
    /// <param name="writer">The canonical snapshot writer.</param>
    /// <param name="fogOfWar">The fog-of-war state to serialize.</param>
    /// <param name="players">The ordered active players.</param>
    private static void WriteFogOfWar(
        BinaryWriter writer,
        FogOfWarState fogOfWar,
        IReadOnlyList<PlayerProductionState> players)
    {
        foreach (PlayerProductionState player in players)
        {
            ReadOnlySpan<ulong> words = fogOfWar.Players[player.PlayerId].ExploredWords;
            foreach (ulong word in words)
            {
                writer.Write(word);
            }
        }
    }

    /// <summary>
    /// Reads persistent explored terrain for every canonical player.
    /// </summary>
    /// <param name="reader">The canonical snapshot reader.</param>
    /// <param name="mode">The restored fog-of-war rule.</param>
    /// <param name="widthInTiles">The restored map width.</param>
    /// <param name="heightInTiles">The restored map height.</param>
    /// <param name="players">The ordered restored players.</param>
    /// <returns>The restored fog-of-war state without derived current sight.</returns>
    private static FogOfWarState ReadFogOfWar(
        BinaryReader reader,
        MultiplayerFogOfWarMode mode,
        int widthInTiles,
        int heightInTiles,
        IReadOnlyList<PlayerProductionState> players)
    {
        var fogOfWar = new FogOfWarState(
            mode,
            widthInTiles,
            heightInTiles,
            players.Select(player => player.PlayerId));
        var words = new ulong[fogOfWar.ExploredWordCount];
        foreach (PlayerProductionState player in players)
        {
            for (int index = 0; index < words.Length; index++)
            {
                words[index] = reader.ReadUInt64();
            }

            fogOfWar.RestoreExplored(player.PlayerId, words);
        }

        return fogOfWar;
    }

    /// <summary>
    /// Reads and applies movement-group metadata kept outside the reusable CCE entity document.
    /// </summary>
    /// <param name="reader">The canonical snapshot reader.</param>
    /// <param name="map">The map containing all restored mobile entities.</param>
    /// <param name="entityCount">The validated total entity count.</param>
    private static void RestoreMovementGroups(
        BinaryReader reader,
        GameMap map,
        int entityCount)
    {
        int groupMemberCount = reader.ReadInt32();
        if ((uint)groupMemberCount > (uint)entityCount)
        {
            throw new InvalidDataException("The movement-group member count is invalid.");
        }

        Dictionary<Guid, MobileEntity> mobileEntities = map.Entities
            .OfType<MobileEntity>()
            .ToDictionary(unit => unit.Id);
        var restoredIds = new HashSet<Guid>();
        for (int index = 0; index < groupMemberCount; index++)
        {
            Guid unitId = ReadGuid(reader, "movement-group unit");
            uint movementGroupId = reader.ReadUInt32();
            if (movementGroupId == 0 ||
                !restoredIds.Add(unitId) ||
                !mobileEntities.TryGetValue(unitId, out MobileEntity? unit))
            {
                throw new InvalidDataException("The snapshot contains invalid movement-group metadata.");
            }

            unit.RestoreMovementGroup(movementGroupId);
        }
    }

    /// <summary>
    /// Reads and validates all player production states in canonical identifier order.
    /// </summary>
    private static (PlayerProductionState[] Production, MultiplayerPlayerState[] Match) ReadPlayers(
        BinaryReader reader)
    {
        int playerCount = reader.ReadInt32();
        if (playerCount is < 1 or > GameRules.MaximumPlayerCount)
        {
            throw new InvalidDataException("The game state snapshot player count is invalid.");
        }

        var identifiers = new HashSet<int>();
        var players = new PlayerProductionState[playerCount];
        var matchPlayers = new MultiplayerPlayerState[playerCount];
        for (int index = 0; index < players.Length; index++)
        {
            int playerId = reader.ReadInt32();
            var faction = (GameSpriteFaction)reader.ReadByte();
            int resources = reader.ReadInt32();
            long earnedResources = reader.ReadInt64();
            int maximumTechnologyLevel = reader.ReadInt32();
            int productionCostPercent = reader.ReadInt32();
            int productionTimePercent = reader.ReadInt32();
            int kills = reader.ReadInt32();
            int losses = reader.ReadInt32();
            int friendlyFireKills = reader.ReadInt32();
            int crushedLosses = reader.ReadInt32();
            int teamId = reader.ReadByte();
            byte declaredAllies = reader.ReadByte();
            bool isEliminated = reader.ReadBoolean();
            uint lastCommandSequence = reader.ReadUInt32();
            if (!identifiers.Add(playerId))
            {
                throw new InvalidDataException("The snapshot contains duplicate players.");
            }

            var player = new PlayerProductionState(
                playerId,
                faction,
                resources,
                maximumTechnologyLevel,
                productionCostPercent,
                productionTimePercent);
            player.Restore(resources);
            player.RestoreEarnedResources(earnedResources);
            player.RestoreCombatRecord(kills, losses, friendlyFireKills, crushedLosses);
            players[index] = player;
            matchPlayers[index] = new MultiplayerPlayerState(
                playerId,
                teamId,
                isEliminated,
                lastCommandSequence,
                declaredAllies);
        }

        return (players, matchPlayers);
    }

    /// <summary>
    /// Writes one production order in stable field order.
    /// </summary>
    private static void WriteOrder(BinaryWriter writer, ProductionOrder order)
    {
        writer.Write(order.Id.ToByteArray());
        writer.Write(order.PlayerId);
        writer.Write(order.ProducerEntityId.ToByteArray());
        writer.Write((byte)order.Kind);
        writer.Write(order.DefinitionId);
        writer.Write(order.TargetEntityId.HasValue);
        if (order.TargetEntityId is Guid targetEntityId)
        {
            writer.Write(targetEntityId.ToByteArray());
        }

        writer.Write(order.TotalCost);
        writer.Write(order.RemainingCost);
        writer.Write(order.RemainingCount);
        writer.Write(order.CompletedCount);
        writer.Write(order.ProgressAccumulator);
        writer.Write(order.BaseTickRate);
        writer.Write(order.IsPaused);
        writer.Write(order.PrototypeConfigurationWord);
    }

    /// <summary>
    /// Reads and validates one production order from stable field order.
    /// </summary>
    private static ProductionOrder ReadOrder(BinaryReader reader)
    {
        Guid id = ReadGuid(reader, "order");
        int playerId = reader.ReadInt32();
        Guid producerEntityId = ReadGuid(reader, "producer");
        var kind = (ProductionOrderKind)reader.ReadByte();
        int definitionId = reader.ReadInt32();
        Guid? targetEntityId = reader.ReadBoolean()
            ? ReadGuid(reader, "target")
            : null;
        int totalCost = reader.ReadInt32();
        int remainingCost = reader.ReadInt32();
        int remainingCount = reader.ReadInt32();
        int completedCount = reader.ReadInt32();
        int progressAccumulator = reader.ReadInt32();
        int baseTickRate = reader.ReadInt32();
        bool isPaused = reader.ReadBoolean();
        return ProductionOrder.Restore(
            id,
            playerId,
            producerEntityId,
            kind,
            definitionId,
            targetEntityId,
            totalCost,
            remainingCost,
            remainingCount,
            completedCount,
            progressAccumulator,
            baseTickRate,
            isPaused,
            reader.ReadInt32());
    }

    /// <summary>
    /// Reads and validates one saved prototype design from stable field order.
    /// </summary>
    private static (Guid FactoryEntityId, int SlotIndex, PrototypeConfiguration Configuration) ReadDesign(
        BinaryReader reader)
    {
        Guid factoryEntityId = ReadGuid(reader, "factory");
        int slotIndex = reader.ReadInt32();
        int configurationWord = reader.ReadInt32();
        if ((uint)slotIndex >= PrototypeDesignStore.SlotCount ||
            (uint)configurationWord > ushort.MaxValue ||
            !PrototypeConfiguration.TryFromConfigurationWord(
                (ushort)configurationWord,
                out PrototypeConfiguration configuration) ||
            !configuration.IsWithinLoadCapacity)
        {
            throw new InvalidDataException("The game state snapshot contains an invalid design.");
        }

        return (factoryEntityId, slotIndex, configuration);
    }

    /// <summary>
    /// Reads one required complete non-empty GUID.
    /// </summary>
    private static Guid ReadGuid(BinaryReader reader, string name)
    {
        byte[] bytes = reader.ReadBytes(16);
        if (bytes.Length != 16)
        {
            throw new InvalidDataException($"The snapshot contains an incomplete {name} identifier.");
        }

        Guid id = new(bytes);
        if (id == Guid.Empty)
        {
            throw new InvalidDataException($"The snapshot contains an empty {name} identifier.");
        }

        return id;
    }
}
