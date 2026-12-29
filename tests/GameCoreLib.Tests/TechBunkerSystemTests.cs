/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies technician entry and deterministic, single-use bunker rewards.</summary>
public sealed class TechBunkerSystemTests
{
    /// <summary>All factions can enter a bunker; the shared action also supports the regular target resolver.</summary>
    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public void TechnicianOpensBunkerAndIsConsumed(int definitionId)
    {
        var (state, technician, bunker) = CreateState(definitionId);
        Assert.Equal(UnitActionKind.RepairBuilding, UnitActionTargetResolver.Resolve([technician], 1, bunker)?.Kind);
        GameCommand command = GameCommand.RepairBuilding(1, 1, technician.Id, bunker.Id);
        Assert.True(state.IsCommandValid(command));
        Assert.False(state.IsCommandValid(GameCommand.RepairBuilding(2, 1, technician.Id, bunker.Id)));

        state.ApplyTick(1, [command]);
        AdvanceUntilOpened(state, bunker);

        Assert.DoesNotContain(technician, state.Map.Entities);
        MobileEntity reward = Assert.Single(state.Map.Entities.OfType<MobileEntity>());
        Assert.Equal(1, reward.OwnerId);
        Assert.Equal(bunker.RewardDefinitionId, reward.DefinitionId);
        Assert.Contains(UnitDefinitionCatalog.BunkerUnits, definition => definition.DefinitionId == reward.DefinitionId);
        Assert.Equal(3, bunker.AnimationIndex);
        Assert.Equal(0, state.Production.Players[1].Losses);
        Assert.Null(UnitActionTargetResolver.Resolve([technician], 1, bunker));
    }

    /// <summary>Every reward can be released, commanded, and recovered without entering the production list.</summary>
    [Theory]
    [InlineData(147)]
    [InlineData(148)]
    [InlineData(149)]
    [InlineData(150)]
    [InlineData(154)]
    [InlineData(155)]
    public void RewardAndSpentBunkerSurviveSnapshots(int rewardDefinitionId)
    {
        var (state, technician, bunker) = CreateState(21);
        bunker.RestoreBunkerState(false, rewardDefinitionId);
        state.ApplyTick(1, [GameCommand.RepairBuilding(1, 1, technician.Id, bunker.Id)]);
        AdvanceUntilOpened(state, bunker);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        TechBunker recovered = Assert.Single(restored.Map.Entities.OfType<TechBunker>());
        Assert.True(recovered.IsOpened);
        Assert.Equal(rewardDefinitionId, recovered.RewardDefinitionId);
        Assert.DoesNotContain(UnitDefinitionCatalog.All, definition => definition.DefinitionId == rewardDefinitionId);

        MobileEntity reward = Assert.Single(state.Map.Entities.OfType<MobileEntity>());
        var move = new GameCommand(1, 2, reward.Id, FixedVector2.FromPixels(20 * 32, 20 * 32));
        Assert.True(state.IsCommandValid(move));
        state.ApplyTick(state.CurrentTick + 1, [move]);
        restored.ApplyTick(restored.CurrentTick + 1, [move]);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));

        MobileEntity second = UnitFactory.Create(UnitDefinitionCatalog.Get(21), FixedVector2.FromPixels(4 * 32, 16 * 32),
            1, new Guid("00000000-0000-0000-0000-000000000002"), 0);
        state.Map.AddEntity(second);
        Assert.False(state.IsCommandValid(GameCommand.RepairBuilding(1, 3, second.Id, bunker.Id)));
    }

    /// <summary>Saving during scripted entry keeps the reward selection and per-entity random stream deterministic.</summary>
    [Fact]
    public void EntrySurvivesSnapshotBeforeRewardSelection()
    {
        var (state, technician, bunker) = CreateState(21);
        state.ApplyTick(1, [GameCommand.RepairBuilding(1, 1, technician.Id, bunker.Id)]);
        for (int tick = 0; tick < 800 && technician.RepairEntryOrigin is null; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.NotNull(technician.RepairEntryOrigin);
        Assert.False(bunker.IsOpened);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        for (int tick = 0; tick < 200 && !bunker.IsOpened; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
            restored.ApplyTick(restored.CurrentTick + 1, []);
        }

        Assert.True(bunker.IsOpened);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>A bunker whose surrounding cells are impassable does not consume its technician.</summary>
    [Fact]
    public void UnreachableBunkerCancelsEntry()
    {
        var (state, technician, bunker) = CreateState(21);
        for (int row = 15; row <= 17; row++)
        {
            for (int column = 15; column <= 17; column++)
            {
                state.Map.Tiles[column, row].Terrain = GameCoreLib.Enums.TerrainAttribute.Impassable;
            }
        }

        state.ApplyTick(1, [GameCommand.RepairBuilding(1, 1, technician.Id, bunker.Id)]);
        Assert.Null(technician.PendingActionKind);
        Assert.Contains(technician, state.Map.Entities);
        Assert.False(bunker.IsOpened);
    }

    /// <summary>A blocked reward exit retains the selected unit and technician across retries and snapshot recovery.</summary>
    [Fact]
    public void BlockedRewardWaitsAndSurvivesSnapshotRecovery()
    {
        var (state, technician, bunker) = CreateState(21);
        bunker.RestoreBunkerState(false, 148);
        technician.AssignAction(UnitActionKind.RepairBuilding, bunker.Id, technician.Position);
        technician.BeginBuildingRepairEntry(bunker.Position);
        technician.PlaceAt(bunker.Position);
        technician.CompleteMovement();
        for (int row = 0; row < state.Map.HeightInTiles; row++)
        {
            for (int column = 0; column < state.Map.WidthInTiles; column++)
            {
                state.Map.Tiles[column, row].Terrain = GameCoreLib.Enums.TerrainAttribute.Impassable;
            }
        }

        new TechBunkerSystem(state.Map).AdvanceTick();
        Assert.False(bunker.IsOpened);
        Assert.Equal(148, bunker.RewardDefinitionId);
        Assert.Contains(technician, state.Map.Entities);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        var openTerrain = new GameMap(state.Map.WidthInTiles, state.Map.HeightInTiles);
        state.Map.CopyTerrainFrom(openTerrain);
        restored.Map.CopyTerrainFrom(openTerrain);

        new TechBunkerSystem(state.Map).AdvanceTick();
        new TechBunkerSystem(restored.Map).AdvanceTick();
        Assert.True(bunker.IsOpened);
        Assert.Equal(148, Assert.Single(state.Map.Entities.OfType<MobileEntity>()).DefinitionId);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Creates an isolated open map with one stable technician and bunker.</summary>
    private static (LockstepGameState State, MobileEntity Technician, TechBunker Bunker) CreateState(int definitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 4711);
        state.AttachGameplayMap(new GameMap(32, 32));
        MobileEntity technician = UnitFactory.Create(UnitDefinitionCatalog.Get(definitionId), FixedVector2.FromPixels(4 * 32, 16 * 32),
            1, new Guid("00000000-0000-0000-0000-000000000001"), 0);
        var bunker = new TechBunker(FixedVector2.FromPixels(16 * 32, 16 * 32), 0, 267);
        bunker.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000151"));
        state.Map.AddEntity(technician);
        state.Map.AddEntity(bunker);
        return (state, technician, bunker);
    }

    /// <summary>Advances one isolated entry with a bounded failure diagnostic.</summary>
    private static void AdvanceUntilOpened(LockstepGameState state, TechBunker bunker)
    {
        for (int tick = 0; tick < 800 && !bunker.IsOpened; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.True(bunker.IsOpened);
    }
}
