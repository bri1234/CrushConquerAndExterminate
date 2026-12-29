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

using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the deterministic prototype commands and their snapshot round trip.
/// </summary>
public sealed class PrototypeCommandTests
{
    private const int PlayerId = 1;
    private static readonly Guid FactoryId = CreateId(1);

    /// <summary>
    /// Verifies that a design-save command fills the addressed slot.
    /// </summary>
    [Fact]
    public void SaveCommandFillsTheAddressedSlot()
    {
        LockstepGameState state = CreateState();
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);

        state.ApplyTick(1, [SaveCommand(1, slot: 5, design)]);

        Assert.True(state.Production.PrototypeDesigns.TryGetDesign(
            FactoryId,
            5,
            out PrototypeDesign saved));
        Assert.Equal(design, saved.Configuration);
    }

    /// <summary>
    /// Verifies that malformed or locked design commands never reach the simulation.
    /// </summary>
    [Fact]
    public void InvalidSaveCommandsAreRejected()
    {
        LockstepGameState state = CreateState();
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);

        Assert.False(state.IsCommandValid(SaveCommand(1, PrototypeDesignStore.SlotCount, design)));
        Assert.False(state.IsCommandValid(SaveCommand(2, slot: -1, design)));
        Assert.False(state.IsCommandValid(GameCommand.SavePrototypeDesign(
            PlayerId,
            3,
            FactoryId,
            designSlot: 0,
            configurationWord: 0x0009)));
        Assert.False(state.IsCommandValid(GameCommand.SavePrototypeDesign(
            PlayerId,
            4,
            FactoryId,
            designSlot: 0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 3).ToConfigurationWord())));
        Assert.False(state.IsCommandValid(GameCommand.SavePrototypeDesign(
            PlayerId,
            5,
            CreateId(99),
            designSlot: 0,
            design.ToConfigurationWord())));
        Assert.True(state.IsCommandValid(SaveCommand(6, slot: 0, design)));
    }

    /// <summary>
    /// Verifies that a production command queues the saved design and the decrease removes it.
    /// </summary>
    [Fact]
    public void ProductionCommandsQueueAndDequeueTheSavedDesign()
    {
        LockstepGameState state = CreateState();
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);
        state.ApplyTick(1, [SaveCommand(1, slot: 0, design)]);

        Assert.False(state.IsCommandValid(
            GameCommand.StartPrototypeProduct(PlayerId, 2, FactoryId, designSlot: 1)));
        state.ApplyTick(2, [GameCommand.StartPrototypeProduct(PlayerId, 3, FactoryId, 0)]);
        state.ApplyTick(3, [GameCommand.StartPrototypeProduct(PlayerId, 4, FactoryId, 0)]);

        Assert.Equal(2, state.Production.GetPrototypeQuantity(PlayerId, FactoryId, 0));
        ProductionOrder order = Assert.Single(state.Production.Orders);
        Assert.Equal(133, order.DefinitionId);
        Assert.Equal(design.ToConfigurationWord(), order.PrototypeConfigurationWord);

        state.ApplyTick(4, [GameCommand.DecreasePrototypeQuantity(PlayerId, 5, FactoryId, 0)]);
        Assert.Equal(1, state.Production.GetPrototypeQuantity(PlayerId, FactoryId, 0));

        state.ApplyTick(5, [GameCommand.DecreasePrototypeQuantity(PlayerId, 6, FactoryId, 0)]);
        Assert.Empty(state.Production.Orders);
        Assert.False(state.IsCommandValid(
            GameCommand.DecreasePrototypeQuantity(PlayerId, 7, FactoryId, 0)));
    }

    /// <summary>
    /// Verifies that a saved design can still be queued and cancelled without the weapons building.
    /// </summary>
    /// <remarks>The sidebar keeps the design slots of such a factory and relies on this rule.</remarks>
    [Fact]
    public void SavedDesignStaysBuildableAfterLosingTheWeaponsBuilding()
    {
        LockstepGameState state = CreateState();
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);
        state.ApplyTick(1, [SaveCommand(1, slot: 0, design)]);

        state.Map.RemoveEntity(WeaponsBuildingLevel.Find(state.Map, PlayerId)!);

        Assert.False(state.IsCommandValid(SaveCommand(2, slot: 1, design)));
        state.ApplyTick(2, [GameCommand.StartPrototypeProduct(PlayerId, 3, FactoryId, 0)]);
        Assert.Equal(1, state.Production.GetPrototypeQuantity(PlayerId, FactoryId, 0));

        state.ApplyTick(3, [GameCommand.DecreasePrototypeQuantity(PlayerId, 4, FactoryId, 0)]);
        Assert.Equal(0, state.Production.GetPrototypeQuantity(PlayerId, FactoryId, 0));
    }

    /// <summary>
    /// Verifies that regular commands must leave the prototype payload untouched.
    /// </summary>
    [Fact]
    public void RegularCommandsRejectPrototypePayload()
    {
        LockstepGameState state = CreateState();

        Assert.False(state.IsCommandValid(new GameCommand(
            PlayerId,
            1,
            GameCommandKind.CancelProduction,
            FactoryId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0,
            prototypeDesignSlot: 0)));
    }

    /// <summary>
    /// Verifies that saved designs survive a snapshot round trip and keep the state hash equal.
    /// </summary>
    [Fact]
    public void SavedDesignsSurviveTheSnapshotRoundTrip()
    {
        LockstepGameState state = CreateState();
        state.ApplyTick(1, [SaveCommand(
            1,
            slot: 0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9))]);
        state.ApplyTick(2, [SaveCommand(
            2,
            slot: 6,
            new PrototypeConfiguration(PrototypeChassisSize.Large, 18))]);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Assert.Equal(5, WeaponsBuildingLevel.Get(restored.Map, PlayerId));

        Assert.Equal(
            [0, 6],
            restored.Production.PrototypeDesigns.GetDesigns(FactoryId)
                .Select(design => design.SlotIndex));
        Assert.True(restored.Production.PrototypeDesigns.TryGetDesign(
            FactoryId,
            6,
            out PrototypeDesign design));
        Assert.Equal(
            new PrototypeConfiguration(PrototypeChassisSize.Large, 18),
            design.Configuration);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Rejects a snapshot that gives one player two weapons buildings.</summary>
    [Fact]
    public void SnapshotRejectsDuplicateWeaponsBuildings()
    {
        LockstepGameState state = CreateState();
        AddBuilding(state.Map, 82, CreateId(3), TilePosition(12, 10), upgradeLevel: 1);

        byte[] snapshot = GameStateSnapshotCodec.Serialize(state);

        Assert.Throws<InvalidDataException>(() => GameStateSnapshotCodec.Deserialize(snapshot));
    }

    /// <summary>Verifies that design-save validation reports its result through the AI query.</summary>
    [Fact]
    public void AiWorldViewEvaluatesPrototypeDesigns()
    {
        LockstepGameState state = CreateState();
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);
        AiWorldView world = AiTestScenario.CreateWorldView(state, PlayerId);

        Assert.Equal(
            PrototypeDesignSaveStatus.CanSave,
            world.EvaluatePrototypeDesign(FactoryId, designSlotIndex: 0, design));
        Assert.True(world.CanSavePrototypeDesign(FactoryId, designSlotIndex: 0, design));
        Assert.Equal(
            PrototypeDesignSaveStatus.InvalidSlot,
            world.EvaluatePrototypeDesign(FactoryId, designSlotIndex: -1, design));
    }

    /// <summary>
    /// Creates a design-save command for the local test player.
    /// </summary>
    private static GameCommand SaveCommand(uint sequence, int slot, PrototypeConfiguration design) =>
        GameCommand.SavePrototypeDesign(
            PlayerId,
            sequence,
            FactoryId,
            slot,
            design.ToConfigurationWord());

    /// <summary>
    /// Creates a lockstep state with one upgraded Remnants factory and weapons building.
    /// </summary>
    private static LockstepGameState CreateState()
    {
        var map = new GameMap(16, 16);
        var player = new PlayerProductionState(PlayerId, GameSpriteFaction.Remnants, 10000);
        player.Restore(10000);
        AddBuilding(map, 78, FactoryId, TilePosition(2, 2), upgradeLevel: 5);
        AddBuilding(map, 81, CreateId(2), TilePosition(10, 10), upgradeLevel: 5);
        return LockstepGameState.Restore(
            currentTick: 0,
            randomSeed: 42,
            map,
            [player],
            new MultiplayerMatchState(
                new Dictionary<int, int> { [PlayerId] = PlayerId },
                MultiplayerVictoryMode.DeathMatch),
            buildingSpeedMultiplier: 1,
            productionStepAccumulator: 0,
            orders: [],
            designs: []);
    }

    /// <summary>
    /// Adds one operational building owned by the local test player.
    /// </summary>
    private static void AddBuilding(
        GameMap map,
        int definitionId,
        Guid entityId,
        FixedVector2 position,
        int upgradeLevel)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            position,
            definition.MaximumHitPoints,
            PlayerId,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(entityId);
        building.RestoreUpgradeLevel(upgradeLevel);
        map.AddEntity(building);
    }

    /// <summary>
    /// Creates a world position from a tile coordinate.
    /// </summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a deterministic non-empty identifier from a small integer.
    /// </summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 1;
        return new Guid(bytes);
    }
}
