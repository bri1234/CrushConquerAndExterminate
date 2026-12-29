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
/// Verifies the queue rules of the sidebar: continuous production, its step down to a counted
/// queue, and the immediate cancellation of a whole order.
/// </summary>
public sealed class ContinuousProductionTests
{
    private const int PlayerId = 1;
    private const int InfantryDefinitionId = 6;
    private static readonly Guid BarracksId = CreateId(1);
    private static readonly Guid FactoryId = CreateId(2);

    /// <summary>A continuous command starts an order that no match ever finishes.</summary>
    [Fact]
    public void ContinuousCommandStartsAnOpenEndedOrder()
    {
        LockstepGameState state = CreateState();

        state.ApplyTick(1, [ContinuousCommand(1)]);

        ProductionOrder order = Assert.Single(state.Production.Orders);
        Assert.True(order.IsContinuous);
        Assert.Equal(ProductionSystem.ContinuousProductionCount, order.RemainingCount);
    }

    /// <summary>The command also turns a counted queue into continuous production.</summary>
    [Fact]
    public void ContinuousCommandTakesOverACountedQueue()
    {
        LockstepGameState state = CreateState();
        state.ApplyTick(1, [RegularCommand(1)]);

        state.ApplyTick(2, [ContinuousCommand(2)]);

        Assert.True(Assert.Single(state.Production.Orders).IsContinuous);
    }

    /// <summary>Continuous production takes neither a further copy nor a second switch.</summary>
    [Fact]
    public void ContinuousOrderRefusesFurtherCopies()
    {
        LockstepGameState state = CreateState();
        state.ApplyTick(1, [ContinuousCommand(1)]);

        Assert.False(state.IsCommandValid(RegularCommand(2)));
        Assert.False(state.IsCommandValid(ContinuousCommand(3)));
    }

    /// <summary>Only the exact continuous count may exceed the regular queue limit.</summary>
    [Fact]
    public void OtherQuantitiesStayBelowTheQueueLimit()
    {
        LockstepGameState state = CreateState();

        Assert.True(state.IsCommandValid(GameCommand.StartProduct(
            PlayerId,
            1,
            BarracksId,
            InfantryDefinitionId,
            ProductionSystem.MaximumProductQueueCount)));
        Assert.False(state.IsCommandValid(GameCommand.StartProduct(
            PlayerId,
            1,
            BarracksId,
            InfantryDefinitionId,
            ProductionSystem.MaximumProductQueueCount + 1)));
        Assert.False(state.IsCommandValid(GameCommand.StartProduct(
            PlayerId,
            1,
            BarracksId,
            InfantryDefinitionId,
            ProductionSystem.ContinuousProductionCount + 1)));
    }

    /// <summary>A building is placed one at a time and can never run continuously.</summary>
    [Fact]
    public void PlacedBuildingsCannotRunContinuously()
    {
        LockstepGameState state = CreateState();
        int buildingDefinitionId = ProductionDefinitionCatalog.All
            .First(product => product.RequiresPlacement)
            .DefinitionId;

        Assert.False(state.IsCommandValid(GameCommand.StartProduct(
            PlayerId,
            1,
            BarracksId,
            buildingDefinitionId,
            ProductionSystem.ContinuousProductionCount,
            TilePosition(6, 6),
            GameCommand.CreateConstructionSiteId(PlayerId, 1))));
    }

    /// <summary>Finished copies leave the order running as continuous production.</summary>
    [Fact]
    public void FinishedCopyKeepsTheOrderRunning()
    {
        LockstepGameState state = CreateState();
        state.ApplyTick(1, [ContinuousCommand(1)]);
        ProductionOrder order = Assert.Single(state.Production.Orders);

        for (int tick = 2; order.CompletedCount < 2; tick++)
        {
            Assert.True(tick < 20_000, "The continuous order never finished its copies.");
            state.ApplyTick(tick, []);
        }

        Assert.Same(order, Assert.Single(state.Production.Orders));
        Assert.True(order.IsContinuous);
        Assert.Equal(ProductionSystem.ContinuousProductionCount - 2, order.RemainingCount);
    }

    /// <summary>One decrease leaves ten counted copies.</summary>
    [Fact]
    public void DecreaseStepsDownToACountedQueue()
    {
        LockstepGameState state = CreateState();
        state.ApplyTick(1, [ContinuousCommand(1)]);

        state.ApplyTick(2, [GameCommand.DecreaseProductQuantity(
            PlayerId,
            2,
            BarracksId,
            InfantryDefinitionId)]);

        ProductionOrder order = Assert.Single(state.Production.Orders);
        Assert.False(order.IsContinuous);
        Assert.Equal(ProductionSystem.ContinuousStepDownCount, order.RemainingCount);
    }

    /// <summary>The cancellation ends a whole queue at once and returns the paid part.</summary>
    [Fact]
    public void CancelEndsTheWholeOrderAndRefundsThePaidCopy()
    {
        LockstepGameState state = CreateState();
        PlayerProductionState player = state.Production.Players[PlayerId];
        int resourcesBefore = player.Resources;
        state.ApplyTick(1, [GameCommand.StartProduct(
            PlayerId,
            1,
            BarracksId,
            InfantryDefinitionId,
            quantity: 5)]);
        for (int tick = 2; tick < 12; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.True(player.Resources < resourcesBefore);
        Guid orderId = state.Production.FindProductOrderId(PlayerId, BarracksId, InfantryDefinitionId)
            ?? throw new InvalidOperationException("The order is missing.");

        state.ApplyTick(12, [GameCommand.CancelProduction(PlayerId, 2, orderId)]);

        Assert.Empty(state.Production.Orders);
        Assert.Equal(resourcesBefore, player.Resources);
    }

    /// <summary>The lookups answer only for the order they are asked about.</summary>
    [Fact]
    public void OrderLookupsFindOnlyRunningOrders()
    {
        LockstepGameState state = CreateState();
        Assert.Null(state.Production.FindProductOrderId(PlayerId, BarracksId, InfantryDefinitionId));
        Assert.Null(state.Production.FindPrototypeOrderId(PlayerId, FactoryId, 0));

        state.ApplyTick(1, [RegularCommand(1)]);
        state.ApplyTick(2, [SaveDesignCommand(2)]);
        Assert.Null(state.Production.FindPrototypeOrderId(PlayerId, FactoryId, 0));

        state.ApplyTick(3, [GameCommand.StartPrototypeProduct(PlayerId, 3, FactoryId, 0)]);

        Assert.NotNull(state.Production.FindProductOrderId(PlayerId, BarracksId, InfantryDefinitionId));
        Assert.Null(state.Production.FindProductOrderId(PlayerId, FactoryId, InfantryDefinitionId));
        Assert.Null(state.Production.FindPrototypeOrderId(PlayerId, FactoryId, 1));
        Assert.NotEqual(
            state.Production.FindProductOrderId(PlayerId, BarracksId, InfantryDefinitionId),
            state.Production.FindPrototypeOrderId(PlayerId, FactoryId, 0));
    }

    /// <summary>A saved design follows the same rules as a regular product.</summary>
    [Fact]
    public void PrototypeDesignsFollowTheSameQueueRules()
    {
        LockstepGameState state = CreateState();
        state.ApplyTick(1, [SaveDesignCommand(1)]);
        GameCommand continuous = GameCommand.StartPrototypeProduct(
            PlayerId,
            2,
            FactoryId,
            0,
            ProductionSystem.ContinuousProductionCount);

        state.ApplyTick(2, [continuous]);

        Assert.True(Assert.Single(state.Production.Orders).IsContinuous);
        Assert.False(state.IsCommandValid(GameCommand.StartPrototypeProduct(PlayerId, 3, FactoryId, 0)));

        state.ApplyTick(3, [GameCommand.DecreasePrototypeQuantity(PlayerId, 3, FactoryId, 0)]);
        Assert.Equal(
            ProductionSystem.ContinuousStepDownCount,
            state.Production.GetPrototypeQuantity(PlayerId, FactoryId, 0));

        Guid orderId = state.Production.FindPrototypeOrderId(PlayerId, FactoryId, 0)
            ?? throw new InvalidOperationException("The order is missing.");
        state.ApplyTick(4, [GameCommand.CancelProduction(PlayerId, 4, orderId)]);
        Assert.Empty(state.Production.Orders);
    }

    /// <summary>The snapshot keeps continuous production without a field of its own.</summary>
    [Fact]
    public void ContinuousOrderSurvivesTheSnapshotRoundTrip()
    {
        LockstepGameState state = CreateState();
        state.ApplyTick(1, [ContinuousCommand(1)]);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Assert.True(Assert.Single(restored.Production.Orders).IsContinuous);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Creates a command queueing one more infantry copy.</summary>
    private static GameCommand RegularCommand(uint sequence) =>
        GameCommand.StartProduct(PlayerId, sequence, BarracksId, InfantryDefinitionId);

    /// <summary>Creates a command producing infantry continuously.</summary>
    private static GameCommand ContinuousCommand(uint sequence) =>
        GameCommand.StartProduct(
            PlayerId,
            sequence,
            BarracksId,
            InfantryDefinitionId,
            ProductionSystem.ContinuousProductionCount);

    /// <summary>Creates a command saving a small prototype on the first slot of the factory.</summary>
    private static GameCommand SaveDesignCommand(uint sequence) =>
        GameCommand.SavePrototypeDesign(
            PlayerId,
            sequence,
            FactoryId,
            designSlot: 0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9).ToConfigurationWord());

    /// <summary>Creates a match with an upgraded barracks, factory and weapons building.</summary>
    private static LockstepGameState CreateState()
    {
        var map = new GameMap(16, 16);
        var player = new PlayerProductionState(PlayerId, GameSpriteFaction.Remnants, 100_000);
        player.Restore(100_000);
        AddBuilding(map, 75, BarracksId, TilePosition(2, 2));
        AddBuilding(map, 78, FactoryId, TilePosition(8, 2));
        AddBuilding(map, 81, CreateId(3), TilePosition(10, 10));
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

    /// <summary>Adds one fully upgraded operational building owned by the test player.</summary>
    private static void AddBuilding(GameMap map, int definitionId, Guid entityId, FixedVector2 position)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            position,
            definition.MaximumHitPoints,
            PlayerId,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(entityId);
        building.RestoreUpgradeLevel(5);
        map.AddEntity(building);
    }

    /// <summary>Creates a world position from a tile coordinate.</summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(column * MapTile.WidthInPixels, row * MapTile.HeightInPixels);

    /// <summary>Creates a deterministic non-empty identifier from a small integer.</summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 1;
        return new Guid(bytes);
    }
}
