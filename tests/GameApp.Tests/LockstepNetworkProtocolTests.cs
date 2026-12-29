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

using GameApp.Networking;
using GameApp.Multiplayer;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies binary multiplayer messages without opening network sockets.
/// </summary>
public sealed class LockstepNetworkProtocolTests
{
    /// <summary>A long opaque configuration survives the same lobby transport used to start and save matches.</summary>
    [Fact]
    public void AiConfigurationRoundTrips()
    {
        var players = CreateLobbyPlayers();
        string configuration = "priorities:" + string.Concat(Enumerable.Range(0, 200).Select(index => $"{index % 10}"));
        players[2] = new MultiplayerLobbyPlayer(3, MultiplayerLobbyPlayerType.Ai, 3, GameSpriteFaction.Remnants, 2, "Argon", true, startPosition: players[2].StartPosition,
            aiSelection: new PlayerAiSelection("argon", configuration));
        byte[] message = LockstepNetworkProtocol.CreateLobbyState(1, 2, players, new MultiplayerMatchOptions());
        var (_, reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            var restored = LockstepNetworkProtocol.ReadLobbyState(reader);
            Assert.Equal(configuration, restored.Players[2].AiSelection!.ConfigurationId);
        }
    }

    /// <summary>
    /// Round-trips the complete lobby state and match options.
    /// </summary>
    [Fact]
    public void LobbyStateRoundTrips()
    {
        MultiplayerLobbyPlayer[] players = CreateLobbyPlayers();
        var options = new MultiplayerMatchOptions
        {
            Resources = 7000,
            AiSkill = MultiplayerAiSkill.High,
            MaximumTechLevel = 4,
            BunkersEnabled = true,
            UnitData = MultiplayerUnitDataMode.Units,
            OilDeposits = MultiplayerOilDeposits.High,
            FogOfWar = MultiplayerFogOfWarMode.Explored,
            VictoryMode = MultiplayerVictoryMode.AllyWin,
            MapSelection = "MLTI_02",
            StartPositions = MultiplayerStartPositionMode.Group,
            IsPreviewMapVisible = true,
        };

        byte[] message = LockstepNetworkProtocol.CreateLobbyState(1, 2, players, options);
        (NetworkMessageType type, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(NetworkMessageType.LobbyState, type);
            var restored = LockstepNetworkProtocol.ReadLobbyState(reader);
            LockstepNetworkProtocol.EnsureConsumed(reader);

            Assert.Equal(1, restored.HostSlot);
            Assert.Equal(2, restored.ClientSlot);
            Assert.Equal(8, restored.Players.Length);
            Assert.Equal("Host", restored.Players[0].PlayerName);
            Assert.Equal("Client", restored.Players[1].PlayerName);
            Assert.Equal("test-ai", restored.Players[2].AiSelection?.FactoryId);
            Assert.Equal("balanced", restored.Players[2].AiSelection?.ConfigurationId);
            Assert.Equal(8, restored.Players[0].StartPosition);
            Assert.Equal(7, restored.Players[1].StartPosition);
            Assert.Equal(7000, restored.MatchOptions.Resources);
            Assert.Equal(MultiplayerAiSkill.High, restored.MatchOptions.AiSkill);
            Assert.Equal(4, restored.MatchOptions.MaximumTechLevel);
            Assert.True(restored.MatchOptions.BunkersEnabled);
            Assert.Equal(MultiplayerUnitDataMode.Units, restored.MatchOptions.UnitData);
            Assert.Equal(MultiplayerOilDeposits.High, restored.MatchOptions.OilDeposits);
            Assert.Equal(MultiplayerFogOfWarMode.Explored, restored.MatchOptions.FogOfWar);
            Assert.Equal(MultiplayerVictoryMode.AllyWin, restored.MatchOptions.VictoryMode);
            Assert.Equal("MLTI_02", restored.MatchOptions.MapSelection);
            Assert.Equal(MultiplayerStartPositionMode.Group, restored.MatchOptions.StartPositions);
            Assert.True(restored.MatchOptions.IsPreviewMapVisible);
        }
    }

    /// <summary>
    /// Round-trips one command batch in canonical field order.
    /// </summary>
    [Fact]
    public void TickBatchRoundTrips()
    {
        Guid unitId = Guid.Parse("90bf190f-4ab5-42e9-8064-50ba80bf05d1");
        var command = new GameCommand(
            2,
            17,
            unitId,
            FixedVector2.FromPixels(12, 34),
            movementGroupId: 23);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(9, [command]);
        (NetworkMessageType type, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(NetworkMessageType.TickBatch, type);
            Assert.Equal(9, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips placement and product data of a production command.
    /// </summary>
    [Fact]
    public void ProductionCommandRoundTrips()
    {
        Guid producerId = Guid.Parse("00000000-0000-0000-0000-000000000072");
        Guid siteId = Guid.Parse("00000000-0000-0000-0000-000000000075");
        GameCommand command = GameCommand.StartProduct(
            playerId: 1,
            sequence: 8,
            producerId,
            definitionId: 75,
            quantity: 1,
            FixedVector2.FromPixels(128, 192),
            siteId);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(3, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(3, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips the producer and definition of an immediate debug unit command.
    /// </summary>
    [Fact]
    public void DebugUnitCommandRoundTrips()
    {
        Guid producerId = Guid.Parse("00000000-0000-0000-0000-000000000078");
        GameCommand command = GameCommand.DebugSpawnUnit(
            playerId: 1,
            sequence: 9,
            producerId,
            definitionId: 125);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(4, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(4, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips the unitless command that immediately upgrades all owned buildings.
    /// </summary>
    [Fact]
    public void DebugBuildingUpgradeCommandRoundTrips()
    {
        GameCommand command = GameCommand.DebugUpgradeAllBuildings(playerId: 1, sequence: 10);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(4, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(4, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips the producer and product of a production queue-decrease command.
    /// </summary>
    [Fact]
    public void ProductionQueueDecreaseCommandRoundTrips()
    {
        Guid producerId = Guid.Parse("00000000-0000-0000-0000-000000000075");
        GameCommand command = GameCommand.DecreaseProductQuantity(
            playerId: 2,
            sequence: 9,
            producerId,
            definitionId: 6);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(4, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(4, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips the slot and configuration word of a prototype design command.
    /// </summary>
    [Fact]
    public void PrototypeDesignCommandRoundTrips()
    {
        Guid factoryId = Guid.Parse("00000000-0000-0000-0000-000000000078");
        GameCommand command = GameCommand.SavePrototypeDesign(
            playerId: 3,
            sequence: 11,
            factoryId,
            designSlot: 6,
            configurationWord: 0xC089);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(5, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(5, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips the slot of a prototype production command.
    /// </summary>
    [Fact]
    public void PrototypeProductionCommandRoundTrips()
    {
        Guid factoryId = Guid.Parse("00000000-0000-0000-0000-000000000079");
        GameCommand command = GameCommand.StartPrototypeProduct(
            playerId: 2,
            sequence: 12,
            factoryId,
            designSlot: 2);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(6, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(6, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips a mobile oil-extractor deployment command and its target reference.
    /// </summary>
    [Fact]
    public void OilExtractorDeploymentCommandRoundTrips()
    {
        Guid vehicleId = Guid.Parse("00000000-0000-0000-0000-000000000047");
        Guid oilPatchId = Guid.Parse("00000000-0000-0000-0000-000000000016");
        GameCommand command = GameCommand.DeployOilExtractor(
            playerId: 1,
            sequence: 9,
            vehicleId,
            oilPatchId);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(4, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(4, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips a building-repair command and both entity references.
    /// </summary>
    [Fact]
    public void BuildingRepairCommandRoundTrips()
    {
        Guid unitId = Guid.Parse("00000000-0000-0000-0000-000000000021");
        Guid buildingId = Guid.Parse("00000000-0000-0000-0000-000000000075");
        GameCommand command = GameCommand.RepairBuilding(1, 10, unitId, buildingId);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(5, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(5, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>Round-trips the command that activates an owned dormant level unit.</summary>
    [Fact]
    public void UnitActivationCommandRoundTrips()
    {
        GameCommand command = GameCommand.ActivateUnit(1, 10, Guid.Parse("00000000-0000-0000-0000-000000000053"));
        byte[] message = LockstepNetworkProtocol.CreateTickBatch(5, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(5, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips a mobile-headquarters deployment command.
    /// </summary>
    [Fact]
    public void HeadquartersDeploymentCommandRoundTrips()
    {
        Guid vehicleId = Guid.Parse("00000000-0000-0000-0000-000000000042");
        GameCommand command = GameCommand.DeployHeadquarters(
            playerId: 1,
            sequence: 10,
            vehicleId);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(5, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(5, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips a building-recycling command.
    /// </summary>
    [Fact]
    public void BuildingRecyclingCommandRoundTrips()
    {
        Guid structureId = Guid.Parse("00000000-0000-0000-0000-000000000116");
        GameCommand command = GameCommand.RecycleBuilding(
            playerId: 1,
            sequence: 11,
            structureId);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(6, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(6, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips a deterministic state snapshot.
    /// </summary>
    [Fact]
    public void StateSnapshotRoundTrips()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 1234);
        state.ApplyTick(1, []);

        byte[] message = LockstepNetworkProtocol.CreateStateSnapshot(state);
        (NetworkMessageType type, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(NetworkMessageType.StateSnapshot, type);
            LockstepGameState restored = LockstepNetworkProtocol.ReadSnapshot(reader);
            LockstepNetworkProtocol.EnsureConsumed(reader);
            Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        }
    }

    /// <summary>
    /// Rejects unknown message types and unparsed trailing bytes.
    /// </summary>
    [Fact]
    public void InvalidEnvelopeIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => LockstepNetworkProtocol.Open([byte.MaxValue]));

        byte[] message = [.. LockstepNetworkProtocol.CreateWelcome(), 1];
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            _ = reader.ReadInt32();
            _ = reader.ReadInt32();
            Assert.Throws<InvalidDataException>(() => LockstepNetworkProtocol.EnsureConsumed(reader));
        }
    }

    /// <summary>
    /// Includes the protocol and map identity in the compatibility handshake.
    /// </summary>
    [Fact]
    public void WelcomeContainsCompatibilityValues()
    {
        MultiplayerMapIdentity[] maps =
        [
            new("MLTI_01", 0x0123_4567_89AB_CDEF),
            new("SP_SURV_01", 0xFEDC_BA98_7654_3210),
        ];
        byte[] message = LockstepNetworkProtocol.CreateWelcome(maps);
        (NetworkMessageType type, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(NetworkMessageType.Welcome, type);
            Assert.Equal(LockstepNetworkProtocol.Version, reader.ReadInt32());
            Assert.Equal(maps, LockstepNetworkProtocol.ReadMapManifest(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips a stop-movement command.
    /// </summary>
    [Fact]
    public void StopMovementCommandRoundTrips()
    {
        Guid unitId = Guid.Parse("00000000-0000-0000-0000-000000000052");
        GameCommand command = GameCommand.StopMovement(
            playerId: 1,
            sequence: 12,
            unitId);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(7, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(7, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips a manual tanker structure-target command.
    /// </summary>
    [Fact]
    public void TankerTargetCommandRoundTrips()
    {
        Guid tankerId = Guid.Parse("00000000-0000-0000-0000-000000000048");
        Guid buildingId = Guid.Parse("00000000-0000-0000-0000-000000000087");
        GameCommand command = GameCommand.AssignTankerTarget(
            playerId: 1,
            sequence: 14,
            tankerId,
            buildingId);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(9, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(9, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips a building-upgrade pause command.
    /// </summary>
    [Fact]
    public void BuildingUpgradePauseCommandRoundTrips()
    {
        Guid orderId = Guid.Parse("00000000-0000-0000-0000-000000000099");
        GameCommand command = GameCommand.PauseBuildingUpgrade(
            playerId: 1,
            sequence: 13,
            orderId);

        byte[] message = LockstepNetworkProtocol.CreateTickBatch(8, [command]);
        (_, BinaryReader reader) = LockstepNetworkProtocol.Open(message);
        using (reader)
        {
            Assert.Equal(8, reader.ReadInt32());
            Assert.Equal(1, reader.ReadInt32());
            Assert.Equal(command, LockstepNetworkProtocol.ReadCommand(reader));
            LockstepNetworkProtocol.EnsureConsumed(reader);
        }
    }

    /// <summary>
    /// Round-trips pause requests and canonical host pause states.
    /// </summary>
    [Fact]
    public void MatchPauseMessagesRoundTrip()
    {
        byte[] request = LockstepNetworkProtocol.CreateMatchPauseRequest(isPaused: true);
        (NetworkMessageType requestType, BinaryReader requestReader) =
            LockstepNetworkProtocol.Open(request);
        using (requestReader)
        {
            Assert.Equal(NetworkMessageType.MatchPauseRequest, requestType);
            Assert.True(requestReader.ReadBoolean());
            LockstepNetworkProtocol.EnsureConsumed(requestReader);
        }

        byte[] state = LockstepNetworkProtocol.CreateMatchPauseState(
            isPaused: true,
            pausedByPlayerId: 2);
        (NetworkMessageType stateType, BinaryReader stateReader) =
            LockstepNetworkProtocol.Open(state);
        using (stateReader)
        {
            Assert.Equal(NetworkMessageType.MatchPauseState, stateType);
            Assert.Equal((true, (int?)2), LockstepNetworkProtocol.ReadMatchPauseState(stateReader));
            LockstepNetworkProtocol.EnsureConsumed(stateReader);
        }

        byte[] resumed = LockstepNetworkProtocol.CreateMatchPauseState(
            isPaused: false,
            pausedByPlayerId: null);
        (_, BinaryReader resumedReader) = LockstepNetworkProtocol.Open(resumed);
        using (resumedReader)
        {
            Assert.Equal((false, (int?)null),
                LockstepNetworkProtocol.ReadMatchPauseState(resumedReader));
        }
    }

    /// <summary>
    /// Creates eight valid canonical lobby slots.
    /// </summary>
    /// <returns>The lobby slots.</returns>
    private static MultiplayerLobbyPlayer[] CreateLobbyPlayers()
    {
        var players = new MultiplayerLobbyPlayer[8];
        for (int index = 0; index < players.Length; index++)
        {
            bool isHuman = index < 2;
            bool isAi = index == 2;
            players[index] = new MultiplayerLobbyPlayer(
                index + 1,
                isHuman
                    ? MultiplayerLobbyPlayerType.Human
                    : isAi
                        ? MultiplayerLobbyPlayerType.Ai
                        : MultiplayerLobbyPlayerType.Empty,
                index + 1,
                (GameSpriteFaction)((index % 3) + 1),
                index,
                isHuman ? index == 0 ? "Host" : "Client" : isAi ? "Computer" : string.Empty,
                isHuman || isAi,
                startPosition: 8 - index,
                aiSelection: isAi ? new PlayerAiSelection("test-ai", "balanced") : null);
        }

        return players;
    }
}
