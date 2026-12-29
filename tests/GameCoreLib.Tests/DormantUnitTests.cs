/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies that dormant level units remain inactive until an owned activation command.</summary>
public sealed class DormantUnitTests
{
    /// <summary>Entering dormancy discards queued movement instead of resuming an old route after activation.</summary>
    [Fact]
    public void DormancyClearsQueuedRouteAndNavigation()
    {
        MobileEntity unit = UnitFactory.Create(UnitDefinitionCatalog.Get(53), FixedVector2.FromPixels(8 * 32, 8 * 32),
            1, new Guid("00000000-0000-0000-0000-000000000053"), 0);
        FixedVector2 destination = FixedVector2.FromPixels(12 * 32, 8 * 32);
        unit.AppendRouteWaypoint(destination, 1);
        unit.SetNavigationPath([destination]);
        unit.SetDormant(100);
        Assert.Empty(unit.RouteWaypoints);
        Assert.Empty(unit.NavigationPath);
        Assert.Equal(unit.Position, unit.Destination);
        Assert.Equal(FixedVector2.Zero, unit.Velocity);
        unit.Activate();
        Assert.Empty(unit.RouteWaypoints);
    }

    /// <summary>Preserves dormancy through a snapshot and rejects normal or foreign commands until activation.</summary>
    [Fact]
    public void DormancySurvivesSnapshotAndActivationRestoresCommands()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 4711);
        MobileEntity unit = UnitFactory.Create(UnitDefinitionCatalog.Get(53), FixedVector2.FromPixels(8 * 32, 8 * 32),
            1, new Guid("00000000-0000-0000-0000-000000000053"), 0);
        unit.SetDormant(100, wakeOnEnemySight: true);
        state.Map.AddEntity(unit);
        var restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        MobileEntity recovered = Assert.Single(restored.Map.Entities.OfType<MobileEntity>());
        Assert.Equal(100, recovered.ActivationTick);
        Assert.True(recovered.WakeOnEnemySight);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));

        var move = new GameCommand(1, 1, unit.Id, FixedVector2.FromPixels(12 * 32, 8 * 32));
        Assert.False(state.IsCommandValid(move));
        Assert.False(state.IsCommandValid(GameCommand.ActivateUnit(2, 1, unit.Id)));
        GameCommand activate = GameCommand.ActivateUnit(1, 1, unit.Id);
        Assert.True(state.IsCommandValid(activate));
        state.ApplyTick(1, [activate]);
        restored.ApplyTick(1, [activate]);
        Assert.False(unit.IsDormant);
        Assert.False(unit.WakeOnEnemySight);
        Assert.True(state.IsCommandValid(move));
        Assert.False(state.IsCommandValid(activate));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>A dormant combat unit cannot acquire or fire at an adjacent enemy.</summary>
    [Fact]
    public void DormantUnitDoesNotFireOrAcquireTargets()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 4711);
        state.AttachGameplayMap(new GameMap(32, 32));
        GameMap map = state.Map;
        MobileEntity unit = UnitFactory.Create(UnitDefinitionCatalog.Get(53), FixedVector2.FromPixels(8 * 32, 8 * 32),
            1, new Guid("00000000-0000-0000-0000-000000000053"), 0);
        MobileEntity enemy = UnitFactory.Create(UnitDefinitionCatalog.Get(21), FixedVector2.FromPixels(9 * 32, 8 * 32),
            2, new Guid("00000000-0000-0000-0000-000000000021"), 0);
        unit.SetDormant(100);
        map.AddEntity(unit);
        map.AddEntity(enemy);
        var combat = new CombatSystem(map);
        for (int tick = 0; tick < 100; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.Null(unit.TargetEntityId);
        Assert.Equal(enemy.MaximumHitPoints, enemy.HitPoints);
        unit.Activate();
        for (int tick = 0; tick < 100 && enemy.HitPoints == enemy.MaximumHitPoints; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.True(enemy.HitPoints < enemy.MaximumHitPoints);
    }
}
