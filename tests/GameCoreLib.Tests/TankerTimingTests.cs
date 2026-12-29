using GameCoreLib.Buildings;
using GameCoreLib.Docking;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks transfer times, packet payments and interrupted tanker persistence.</summary>
public sealed class TankerTimingTests
{
    /// <summary>Loading waits 61 transfer steps, then moves one oil unit per step for 400 steps.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void LoadingFollowsOriginalStepsAcrossBothSimulationPhases(int startTick)
    {
        var (state, tanker, building) = CreateDocked(unloading: false);
        tanker.BeginTankerLoading();
        int originalOil = building.OilContent;
        var system = new TankerSystem(state.Map, state.Production.Players, startTick);
        int finishTick = 308 + startTick;
        for (int tick = startTick + 1; tick <= finishTick; tick++)
        {
            system.AdvanceTick();
            int expected = Math.Clamp(tick * 30 / 20 - startTick * 30 / 20 - 61, 0, 400);
            Assert.Equal(expected, tanker.TankContent);
            Assert.Equal(originalOil - expected, building.OilContent);
            Assert.Equal(expected == 400 ? TankerState.LeavingOilExtractor : TankerState.Loading, tanker.TankerState);
        }
        Assert.Equal(0, tanker.TankerLoadingDelaySteps);
    }

    /// <summary>Payments use global 32-step boundaries and the captured power-station level.</summary>
    [Theory]
    [InlineData(0, 400, 0)]
    [InlineData(0, 400, 21)]
    [InlineData(0, 400, 22)]
    [InlineData(1, 420, 1)]
    [InlineData(2, 440, 20)]
    [InlineData(3, 460, 42)]
    [InlineData(4, 480, 43)]
    [InlineData(5, 500, 0)]
    [InlineData(5, 500, 21)]
    public void UnloadingPaysPacketsAtOriginalGlobalBoundaries(int level, int total, int startTick)
    {
        var (state, tanker, building) = CreateDocked(unloading: true);
        building.RestoreUpgradeLevel(level);
        tanker.BeginTankerUnloading(UpgradeEffectResolver.GetOilConversionFactor(level));
        // An upgrade during unloading must not change this delivery's captured resource buffer.
        building.RestoreUpgradeLevel(5 - level);
        var system = new TankerSystem(state.Map, state.Production.Players, startTick);
        int firstBoundary = startTick * 30 / 20 / 32;
        int packets = (total + 31) / 32;
        int finishTick = ((firstBoundary + packets) * 32 * 20 + 29) / 30;
        for (int tick = startTick + 1; tick <= finishTick; tick++)
        {
            system.AdvanceTick();
            int expected = Math.Min(total, (tick * 30 / 20 / 32 - firstBoundary) * 32);
            Assert.Equal(expected, state.Production.Players[1].Resources);
            Assert.Equal(expected == total ? TankerState.LeavingPowerStation : TankerState.Unloading, tanker.TankerState);
        }
        Assert.Equal(0, tanker.TankContent);
        Assert.Equal(0, tanker.TankerUnloadResources);
    }

    /// <summary>A depleted extractor releases a partial load after the same initial delay.</summary>
    [Fact]
    public void LoadingStopsAtDepletedOilWithoutCreatingResources()
    {
        var (state, tanker, building) = CreateDocked(unloading: false);
        building.RestoreOilState(3, false);
        tanker.BeginTankerLoading();
        var system = new TankerSystem(state.Map, state.Production.Players, 0);
        for (int tick = 1; tick <= 44; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(3, tanker.TankContent);
        Assert.Equal(0, building.OilContent);
        Assert.Equal(TankerState.LeavingOilExtractor, tanker.TankerState);
    }

    /// <summary>Snapshots preserve warm-up, loading progress and partially paid resource packets.</summary>
    [Theory]
    [InlineData(false, 17)]
    [InlineData(false, 100)]
    [InlineData(true, 101)]
    public void SnapshotContinuesTransferAtTheSameTick(bool unloading, int snapshotTick)
    {
        var (state, tanker, _) = CreateDocked(unloading);
        if (unloading)
        {
            tanker.BeginTankerUnloading(UpgradeEffectResolver.GetOilConversionFactor(5));
        }
        else
        {
            tanker.BeginTankerLoading();
        }

        for (int tick = 1; tick <= snapshotTick; tick++)
        {
            state.ApplyTick(tick, []);
        }

        var restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        var restoredTanker = Assert.Single(restored.Map.Entities.OfType<Vehicle>());
        Assert.Equal(tanker.TankerLoadingDelaySteps, restoredTanker.TankerLoadingDelaySteps);
        Assert.Equal(tanker.TankerUnloadResources, restoredTanker.TankerUnloadResources);
        for (int tick = snapshotTick + 1; tick <= 360; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
            Assert.Equal(tanker.TankContent, restoredTanker.TankContent);
            Assert.Equal(state.Production.Players[1].Resources, restored.Production.Players[1].Resources);
        }
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        if (unloading)
        {
            Assert.Equal(500, state.Production.Players[1].Resources);
        }
    }

    /// <summary>Cancelled payments leave only unpaid whole oil available when the tanker returns.</summary>
    [Theory]
    [InlineData(0, 368, 400)]
    [InlineData(5, 374, 499)]
    public void InterruptingAndResumingCannotPayForTheSameOilTwice(int level, int remainingOil, int total)
    {
        var (state, tanker, building) = CreateDocked(unloading: true);
        int factor = UpgradeEffectResolver.GetOilConversionFactor(level);
        tanker.BeginTankerUnloading(factor);
        int paid = tanker.UnloadResources();
        Assert.Equal(32, paid);
        tanker.ParkTanker();
        Assert.Equal(remainingOil, tanker.TankContent);
        Assert.Equal(0, tanker.TankerUnloadResources);
        tanker = Assert.IsType<Vehicle>(GameLevelArchiveData.CreateEntity(GameLevelArchiveData.CreateEntityDocument(tanker)));
        tanker.AssignTankerRoute(TankerState.BackingIntoPowerStation, building.Id, tanker.Position);
        tanker.BeginTankerUnloading(factor);
        while (tanker.TankerUnloadResources > 0)
        {
            paid += tanker.UnloadResources();
        }

        Assert.Equal(total, paid);
        Assert.Equal(0, tanker.TankContent);
    }

    /// <summary>Current archives require valid timing fields and a resource buffer matching the cargo.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void InvalidOrMissingTransferStateIsRejected(bool unloading, bool missing)
    {
        var (_, tanker, _) = CreateDocked(unloading);
        if (unloading)
        {
            tanker.BeginTankerUnloading(65536);
        }
        else
        {
            tanker.BeginTankerLoading();
        }

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(tanker);
        if (unloading)
        {
            document.TankerUnloadResources = missing ? null : 401;
        }
        else
        {
            document.TankerLoadingDelaySteps = missing ? null : 62;
        }

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateEntity(document));
    }

    /// <summary>Creates one operational building and its stationary tanker on the authoritative map.</summary>
    private static (LockstepGameState State, Vehicle Tanker, Building Building) CreateDocked(bool unloading)
    {
        var player = new PlayerProductionState(1, GameSpriteFaction.Remnants, 0);
        var state = LockstepGameState.CreateInitialState([player], randomSeed: 7);
        var definition = BuildingDefinitionCatalog.Get(unloading ? 84 : 87);
        var building = new Building(FixedVector2.FromPixels(512, 512), definition.MaximumHitPoints, 1,
            definition.Id, definition.SpriteId);
        state.Map.AddEntity(building);
        var unit = UnitDefinitionCatalog.Get(48);
        var tanker = new Vehicle(FixedVector2.FromPixels(64, 64), unit.MaximumHitPoints, 1, 48, unit.SpriteId);
        Assert.True(new DockingPositionResolver(state.Map).TryResolve(tanker, building, out var positions));
        tanker.Position = positions.DockPosition;
        tanker.RestoreTankContent(unloading ? 400 : 0);
        tanker.AssignTankerRoute(unloading ? TankerState.BackingIntoPowerStation : TankerState.BackingIntoOilExtractor,
            building.Id, tanker.Position);
        state.Map.AddEntity(tanker);
        return (state, tanker, building);
    }
}
