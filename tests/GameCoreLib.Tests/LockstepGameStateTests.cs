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

using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Entity;
using GameCoreLib.Buildings;
using GameCoreLib.Map;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic lockstep execution, hashing, and snapshot recovery.
/// </summary>
public sealed class LockstepGameStateTests
{
    /// <summary>
    /// Verifies that equal command streams produce equal state hashes.
    /// </summary>
    [Fact]
    public void EqualCommandStreamsRemainSynchronized()
    {
        LockstepGameState first = CreateStateWithVehicle(42);
        LockstepGameState second = CreateStateWithVehicle(42);
        GameCommand command = CreateMoveCommand(first, 1, 1, 700, 400);

        for (int tick = 1; tick <= 30; tick++)
        {
            GameCommand[] commands = tick == 1 ? [command] : [];
            first.ApplyTick(tick, commands);
            second.ApplyTick(tick, commands);
        }

        Assert.Equal(GameStateHasher.Compute(first), GameStateHasher.Compute(second));
    }

    /// <summary>
    /// Verifies that a changed game state produces a different hash.
    /// </summary>
    [Fact]
    public void ChangedStateProducesDifferentHash()
    {
        LockstepGameState first = CreateStateWithVehicle(42);
        LockstepGameState second = CreateStateWithVehicle(42);
        first.ApplyTick(1, [CreateMoveCommand(first, 1, 1, 700, 400)]);
        second.ApplyTick(1, []);

        Assert.NotEqual(GameStateHasher.Compute(first), GameStateHasher.Compute(second));
    }

    /// <summary>
    /// Stops movement while retaining a pending entity-targeted action.
    /// </summary>
    [Fact]
    public void StopMovementCommandRetainsPendingAction()
    {
        LockstepGameState state = CreateStateWithVehicle(45);
        Vehicle vehicle = Assert.Single(state.Map.Entities.OfType<Vehicle>());
        Guid targetId = new("00000000-0000-0000-0000-000000000016");
        var oilPatch = new OilPatch(FixedVector2.FromPixels(700, 400), ownerId: 0, spriteId: 16);
        oilPatch.RestorePersistentState(targetId);
        state.Map.AddEntity(oilPatch);
        vehicle.AssignAction(
            GameCoreLib.Actions.UnitActionKind.DeployOilExtractor,
            targetId,
            FixedVector2.FromPixels(700, 400));

        while (state.CurrentTick < GameRules.TicksPerSecond * 2 &&
               vehicle.Velocity == FixedVector2.Zero)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.NotEqual(vehicle.Position, vehicle.Destination);
        Assert.NotEqual(FixedVector2.Zero, vehicle.Velocity);

        state.ApplyTick(
            state.CurrentTick + 1,
            [GameCommand.StopMovement(1, 1, vehicle.Id)]);

        Assert.Equal(vehicle.Position, vehicle.Destination);
        Assert.Equal(FixedVector2.Zero, vehicle.Velocity);
        Assert.Empty(vehicle.NavigationPath);
        Assert.Equal(GameCoreLib.Actions.UnitActionKind.DeployOilExtractor, vehicle.PendingActionKind);
        Assert.Equal(targetId, vehicle.TargetEntityId);
    }

    /// <summary>
    /// Verifies that a desynchronized client can replace its state and continue seamlessly.
    /// </summary>
    [Fact]
    public void SnapshotRecoveryContinuesWithHostState()
    {
        LockstepGameState host = CreateStateWithVehicle(42);
        LockstepGameState client = CreateStateWithVehicle(42);
        host.ApplyTick(1, [CreateMoveCommand(host, 1, 1, 700, 400)]);
        client.ApplyTick(1, []);
        Assert.NotEqual(GameStateHasher.Compute(host), GameStateHasher.Compute(client));

        client = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(host));
        for (int tick = 2; tick <= 20; tick++)
        {
            host.ApplyTick(tick, []);
            client.ApplyTick(tick, []);
        }

        Assert.Equal(host.CurrentTick, client.CurrentTick);
        Assert.Equal(GameStateHasher.Compute(host), GameStateHasher.Compute(client));
    }

    /// <summary>
    /// Preserves the host-selected flow-field mode and active movement groups in snapshots.
    /// </summary>
    [Fact]
    public void SnapshotPreservesFlowFieldModeAndMovementGroup()
    {
        LockstepGameState state = CreateStateWithVehicle(42);
        MobileEntity unit = Assert.Single(state.Map.Entities.OfType<MobileEntity>());
        state.ApplyTick(
            1,
            [new GameCommand(
                playerId: 1,
                sequence: 1,
                unit.Id,
                FixedVector2.FromPixels(700, 400),
                movementGroupId: 31)]);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Assert.True(restored.FlowFieldsEnabled);
        Assert.Equal(
            31U,
            Assert.Single(restored.Map.Entities.OfType<MobileEntity>()).MovementGroupId);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Makes the disabled flow-field mode authoritative snapshot and hash state.
    /// </summary>
    [Fact]
    public void DisabledFlowFieldsParticipateInSnapshotAndHash()
    {
        LockstepGameState enabled = LockstepGameState.CreateInitialState(1, 42);
        LockstepGameState disabled = LockstepGameState.CreateInitialState(
            1,
            42,
            flowFieldsEnabled: false);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(disabled));

        Assert.False(restored.FlowFieldsEnabled);
        Assert.NotEqual(GameStateHasher.Compute(enabled), GameStateHasher.Compute(disabled));
        Assert.Equal(GameStateHasher.Compute(disabled), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Verifies that a vehicle definition is part of canonical snapshots and state hashes.
    /// </summary>
    [Fact]
    public void VehicleDefinitionParticipatesInCanonicalState()
    {
        Guid id = new("00000000-0000-0000-0000-000000000042");
        var firstVehicle = new Vehicle(FixedVector2.Zero, 100, 1, 42, 237);
        firstVehicle.RestorePersistentState(id);
        var secondVehicle = new Vehicle(FixedVector2.Zero, 100, 1, 43, 237);
        secondVehicle.RestorePersistentState(id);
        LockstepGameState first = LockstepGameState.CreateInitialState(1, 7);
        first.Map.AddEntity(firstVehicle);
        LockstepGameState second = LockstepGameState.CreateInitialState(1, 7);
        second.Map.AddEntity(secondVehicle);

        Assert.NotEqual(GameStateHasher.Compute(first), GameStateHasher.Compute(second));

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(first));
        Assert.Equal(42, Assert.Single(restored.Map.Entities.OfType<Vehicle>()).DefinitionId);
    }

    /// <summary>
    /// Verifies that an active production order survives recovery and then completes identically.
    /// </summary>
    [Fact]
    public void ProductionOrderContinuesIdenticallyAfterSnapshotRecovery()
    {
        LockstepGameState host = LockstepGameState.CreateInitialState(1, 42);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(75);
        var barracks = new Building(
            FixedVector2.FromPixels(5 * MapTile.WidthInPixels, 5 * MapTile.HeightInPixels),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);
        barracks.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000075"));
        host.Map.AddEntity(barracks);

        GameCommand command = GameCommand.StartProduct(
            playerId: 1,
            sequence: 1,
            barracks.Id,
            definitionId: 6);
        Assert.True(host.IsCommandValid(command));
        host.ApplyTick(1, [command]);
        for (int tick = 2; tick <= 40; tick++)
        {
            host.ApplyTick(tick, []);
        }

        LockstepGameState recovered = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(host));
        Assert.Single(recovered.Production.Orders);
        Assert.Equal(GameStateHasher.Compute(host), GameStateHasher.Compute(recovered));

        for (int tick = 41; tick <= 260; tick++)
        {
            host.ApplyTick(tick, []);
            recovered.ApplyTick(tick, []);
        }

        Assert.Empty(host.Production.Orders);
        Assert.Single(host.Map.Entities.OfType<Infantry>());
        Assert.Equal(GameStateHasher.Compute(host), GameStateHasher.Compute(recovered));
    }

    /// <summary>
    /// Verifies that repeated product commands raise one counter that decrease commands lower again.
    /// </summary>
    [Fact]
    public void ProductCommandsRaiseAndLowerOneQueueCounter()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(75);
        var barracks = new Building(
            FixedVector2.FromPixels(5 * MapTile.WidthInPixels, 5 * MapTile.HeightInPixels),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);
        barracks.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000075"));
        state.Map.AddEntity(barracks);

        GameCommand decreaseWithoutOrder = GameCommand.DecreaseProductQuantity(
            playerId: 1,
            sequence: 1,
            barracks.Id,
            definitionId: 6);
        Assert.False(state.IsCommandValid(decreaseWithoutOrder));

        state.ApplyTick(1, [
            GameCommand.StartProduct(1, 2, barracks.Id, definitionId: 6),
            GameCommand.StartProduct(1, 3, barracks.Id, definitionId: 6),
        ]);

        ProductionOrder order = Assert.Single(state.Production.Orders);
        Assert.Equal(2, order.RemainingCount);

        GameCommand decrease = GameCommand.DecreaseProductQuantity(
            playerId: 1,
            sequence: 4,
            barracks.Id,
            definitionId: 6);
        Assert.True(state.IsCommandValid(decrease));
        state.ApplyTick(2, [decrease]);

        Assert.Equal(1, Assert.Single(state.Production.Orders).RemainingCount);

        state.ApplyTick(3, [GameCommand.DecreaseProductQuantity(1, 5, barracks.Id, 6)]);

        Assert.Empty(state.Production.Orders);
        Assert.Equal(
            GameStateHasher.Compute(state),
            GameStateHasher.Compute(GameStateSnapshotCodec.Deserialize(
                GameStateSnapshotCodec.Serialize(state))));
    }

    /// <summary>
    /// Verifies that a foreign player cannot lower another player's production counter.
    /// </summary>
    [Fact]
    public void QueueDecreaseCommandRejectsForeignPlayerAndPlacedBuildings()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(75);
        var barracks = new Building(
            FixedVector2.FromPixels(5 * MapTile.WidthInPixels, 5 * MapTile.HeightInPixels),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);
        barracks.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000075"));
        state.Map.AddEntity(barracks);
        state.ApplyTick(1, [GameCommand.StartProduct(1, 1, barracks.Id, definitionId: 6)]);

        Assert.False(state.IsCommandValid(
            GameCommand.DecreaseProductQuantity(2, 1, barracks.Id, definitionId: 6)));
        Assert.False(state.IsCommandValid(
            GameCommand.DecreaseProductQuantity(1, 2, barracks.Id, definitionId: 21)));
        Assert.Equal(1, Assert.Single(state.Production.Orders).RemainingCount);
    }

    /// <summary>
    /// Creates the faction-specific multiplayer starting force for every assigned player.
    /// </summary>
    [Fact]
    public void AssignedStartPositionsCreateFactionStartingForces()
    {
        PlayerProductionState[] players =
        [
            new(1, GameSpriteFaction.Remnants, 5000),
            new(2, GameSpriteFaction.Ashborn, 5000),
            new(3, GameSpriteFaction.Mechanoids, 5000),
        ];
        LockstepGameState state = LockstepGameState.CreateInitialState(players, 42);
        var map = new GameMap(100, 100);
        var assignments = new Dictionary<int, StartPosition>
        {
            [1] = new() { PosX = 320, PosY = 320 },
            [2] = new() { PosX = 1280, PosY = 320 },
            [3] = new() { PosX = 2240, PosY = 320 },
        };

        state.AttachGameplayMap(map, assignments);

        Assert.Equal(12, map.Entities.Count);
        AssertStartingForce(map, ownerId: 1, mobileHeadquartersId: 42, drillId: 45, infantryId: 6);
        AssertStartingForce(map, ownerId: 2, mobileHeadquartersId: 43, drillId: 46, infantryId: 7);
        AssertStartingForce(map, ownerId: 3, mobileHeadquartersId: 44, drillId: 47, infantryId: 8);
        Assert.Equal(
            new Guid("00000001-0001-0000-5354-415254000001"),
            Assert.Single(map.Entities.OfType<Vehicle>(), unit => unit.DefinitionId == 42).Id);
        Assert.Equal(
            new Guid("00000003-0002-0000-5354-415254000001"),
            Assert.Single(map.Entities.OfType<Vehicle>(), unit => unit.DefinitionId == 47).Id);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Validates commands in sequence after preceding commands have changed production.</summary>
    [Fact]
    public void CommandValidationSeesEarlierCommandsInTheSameTick()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        Building barracks = AddBarracks(state.Map);
        int resources = state.Production.Players[1].Resources;
        GameCommand start = GameCommand.StartProduct(1, 1, barracks.Id, definitionId: 6);
        GameCommand decrease = GameCommand.DecreaseProductQuantity(1, 2, barracks.Id, definitionId: 6);
        GameCommand foreign = GameCommand.StartProduct(2, 1, barracks.Id, definitionId: 6);
        Assert.True(state.IsCommandValid(start));
        Assert.False(state.IsCommandValid(decrease));
        Assert.False(state.IsCommandValid(foreign));

        state.ApplyTick(1, [decrease, foreign, start]);

        Assert.Empty(state.Production.Orders);
        Assert.Equal(resources, state.Production.Players[1].Resources);
    }

    /// <summary>Uses the current map and economy after fresh map attachment or restored terrain attachment.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CommandExecutionUsesCurrentMapAndProduction(bool restoreSnapshot)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, 42);
        AddBarracks(state.Map);
        state.ApplyTick(1, []);
        if (restoreSnapshot)
        {
            state = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        }

        GameMap previousMap = state.Map;
        ProductionSystem previousProduction = state.Production;
        var currentMap = new GameMap(previousMap.WidthInTiles, previousMap.HeightInTiles);
        if (restoreSnapshot)
        {
            state.AttachGameplayTerrain(currentMap);
        }
        else
        {
            state.AttachGameplayMap(currentMap);
        }

        Building barracks = restoreSnapshot
            ? Assert.Single(currentMap.Entities.OfType<Building>())
            : AddBarracks(currentMap);
        var rallyPoint = FixedVector2.FromPixels(640, 640);
        state.ApplyTick(2, [
            GameCommand.StartProduct(1, 1, barracks.Id, definitionId: 6),
            GameCommand.SetProducerRallyPoint(1, 2, barracks.Id, rallyPoint, isSet: true),
        ]);

        Assert.Equal(barracks.Id, Assert.Single(state.Production.Orders).ProducerEntityId);
        Assert.Equal(rallyPoint, barracks.RallyPoint);
        if (restoreSnapshot)
        {
            Assert.Empty(previousMap.Entities);
        }
        else
        {
            Assert.Null(Assert.Single(previousMap.Entities.OfType<Building>()).RallyPoint);
            Assert.NotSame(previousProduction, state.Production);
            Assert.Empty(previousProduction.Orders);
        }
    }

    /// <summary>Adds a deterministic operational producer for command-boundary tests.</summary>
    private static Building AddBarracks(GameMap map)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(75);
        var barracks = new Building(
            FixedVector2.FromPixels(5 * MapTile.WidthInPixels, 5 * MapTile.HeightInPixels),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);
        barracks.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000075"));
        map.AddEntity(barracks);
        return barracks;
    }

    /// <summary>
    /// Creates a move command for one of the state's player-owned units.
    /// </summary>
    /// <param name="state">The source state.</param>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The command sequence.</param>
    /// <param name="x">The destination x-coordinate.</param>
    /// <param name="y">The destination y-coordinate.</param>
    /// <returns>The move command.</returns>
    private static GameCommand CreateMoveCommand(
        LockstepGameState state,
        int playerId,
        uint sequence,
        int x,
        int y)
    {
        Guid unitId = state.Map.Entities.OfType<Vehicle>().Single(unit => unit.OwnerId == playerId).Id;
        return new GameCommand(playerId, sequence, unitId, FixedVector2.FromPixels(x, y));
    }

    /// <summary>
    /// Creates a deterministic state containing one regular map vehicle.
    /// </summary>
    /// <param name="definitionId">The vehicle definition identifier.</param>
    /// <returns>The initialized state.</returns>
    private static LockstepGameState CreateStateWithVehicle(int definitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(100, 100),
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId,
            spriteId: 237);
        vehicle.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000051"));
        state.Map.AddEntity(vehicle);
        return state;
    }

    /// <summary>
    /// Verifies the expected mobile-unit definitions owned by one player.
    /// </summary>
    /// <param name="map">The map containing the starting force.</param>
    /// <param name="ownerId">The expected owner identifier.</param>
    /// <param name="mobileHeadquartersId">The expected mobile-headquarters definition.</param>
    /// <param name="drillId">The expected mobile oil-extractor definition.</param>
    /// <param name="infantryId">The expected basic infantry definition.</param>
    private static void AssertStartingForce(
        GameMap map,
        int ownerId,
        int mobileHeadquartersId,
        int drillId,
        int infantryId)
    {
        GameEntity[] entities = map.Entities.Where(entity => entity.OwnerId == ownerId).ToArray();
        Assert.Empty(entities.OfType<Building>());
        Assert.Equal(
            [mobileHeadquartersId, drillId],
            entities.OfType<Vehicle>().Select(vehicle => vehicle.DefinitionId).Order().ToArray());
        Assert.All(entities.OfType<Infantry>(), infantry => Assert.Equal(infantryId, infantry.DefinitionId));
        Assert.Equal(2, entities.OfType<Infantry>().Count());
    }
}
