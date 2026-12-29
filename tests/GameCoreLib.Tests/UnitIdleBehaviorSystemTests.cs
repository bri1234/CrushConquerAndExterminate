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

using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using System.Text.Json;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the idle behaviour of standing infantry: schedule, turning, and poses.
/// </summary>
public sealed class UnitIdleBehaviorSystemTests
{
    /// <summary>The Machine Gunner, whose 39-frame pose is the longest of the Remnants.</summary>
    private const int MachineGunnerDefinitionId = 6;

    /// <summary>The Grenadier, the definition that may hold its frozen attack image.</summary>
    private const int GrenadierDefinitionId = 9;

    /// <summary>The Rocketeer, the only definition whose pose spreads to its neighbours.</summary>
    private const int RocketLauncherDefinitionId = 15;

    /// <summary>Uses a shorter delay before the first idle action.</summary>
    [Fact]
    public void TheFirstActionIsScheduledWithTheShortInitialSpread()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);

        new UnitIdleBehaviorSystem(map, currentTick: 0).AdvanceTick();

        // Converting the initial delay from 30 Hz to 20 Hz truncates to 170 ticks.
        Assert.InRange(unit.NextIdleActionTick, 1, 171);
    }

    /// <summary>
    /// Turns or poses a unit that is left standing, and never on the very first ticks.
    /// </summary>
    [Fact]
    public void AStandingUnitActsAfterItsScheduledTick()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);
        byte initialAngle = unit.BodyAngle;

        int actedAtTick = 0;
        for (int tick = 0; tick < 2000 && actedAtTick == 0; tick++)
        {
            new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
            if (unit.BodyAngle != initialAngle || unit.IsPlayingIdlePose)
            {
                actedAtTick = tick + 1;
            }
        }

        Assert.True(actedAtTick > 0, "A standing unit must act.");
        Assert.InRange(actedAtTick, 2, 2000);
    }

    /// <summary>
    /// Plays the idle pose exactly once and returns the unit to its standing image.
    /// </summary>
    [Fact]
    public void APoseRunsForOnePlaybackAndThenEnds()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);
        Assert.True(UnitIdleBehaviorCatalog.TryGet(
            MachineGunnerDefinitionId,
            out UnitIdleBehavior? behavior));

        int tick = 0;
        while (!unit.IsPlayingIdlePose && tick < 20000)
        {
            new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
            tick++;
        }

        Assert.True(unit.IsPlayingIdlePose, "The unit must reach its idle pose.");
        Assert.Equal(UnitIdlePoseKind.Pose, unit.IdlePoseKind);
        Assert.Equal(behavior!.Pose!.Selector, unit.RawAnimationSelector);

        // Turn south before it starts the undirected pose.
        Assert.Equal(0x80, unit.BodyAngle);

        int poseTicks = 0;
        while (unit.IsPlayingIdlePose && poseTicks < 1000)
        {
            new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
            tick++;
            poseTicks++;
        }

        Assert.Equal(behavior.Pose.DurationTicks, poseTicks);
        Assert.Equal(-1, unit.RawAnimationSelector);
        Assert.Equal(UnitIdlePoseKind.None, unit.IdlePoseKind);
    }

    /// <summary>
    /// Ends a running pose as soon as the unit receives an order.
    /// </summary>
    [Fact]
    public void AnOrderInterruptsARunningPose()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);

        int tick = 0;
        while (!unit.IsPlayingIdlePose && tick < 20000)
        {
            new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
            tick++;
        }

        Assert.True(unit.IsPlayingIdlePose, "The unit must reach its idle pose.");
        unit.AssignDestination(TilePosition(14, 14));
        new UnitIdleBehaviorSystem(map, tick).AdvanceTick();

        Assert.False(unit.IsPlayingIdlePose);
        Assert.Equal(-1, unit.RawAnimationSelector);
    }

    /// <summary>
    /// Leaves a unit alone that is walking, so that no action interrupts an order.
    /// </summary>
    [Fact]
    public void AUnitUnderOrdersNeverActs()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);
        byte initialAngle = unit.BodyAngle;
        unit.AssignDestination(TilePosition(20, 20));

        for (int tick = 0; tick < 2000; tick++)
        {
            new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
        }

        Assert.Equal(0, unit.NextIdleActionTick);
        Assert.Equal(initialAngle, unit.BodyAngle);
        Assert.False(unit.IsPlayingIdlePose);
    }

    /// <summary>Leaves stationary vehicles untouched.</summary>
    [Fact]
    public void AStandingVehicleNeverActs()
    {
        var map = CreateMap();
        UnitDefinition definition = UnitDefinitionCatalog.Get(54);
        var vehicle = new Vehicle(
            TilePosition(10, 10),
            definition.MaximumHitPoints,
            1,
            54,
            definition.SpriteId);
        vehicle.RestorePersistentState(CreateId(1));
        map.AddEntity(vehicle);
        byte initialAngle = vehicle.BodyAngle;

        for (int tick = 0; tick < 2000; tick++)
        {
            new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
        }

        Assert.Equal(initialAngle, vehicle.BodyAngle);
        Assert.Equal(-1, vehicle.RawAnimationSelector);
    }

    /// <summary>
    /// Holds the frozen attack image of the only two definitions that carry that choice.
    /// </summary>
    [Fact]
    public void TheGrenadierEventuallyHoldsItsAttackImage()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, GrenadierDefinitionId, TilePosition(10, 10), 1);

        int tick = 0;
        while (unit.IdlePoseKind != UnitIdlePoseKind.AttackPose && tick < 40000)
        {
            new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
            tick++;
        }

        Assert.Equal(UnitIdlePoseKind.AttackPose, unit.IdlePoseKind);

        // The held image is the attack bank of the unit, not a direct sequence.
        Assert.Equal(-1, unit.RawAnimationSelector);

        int poseTicks = 0;
        while (unit.IsPlayingIdlePose && poseTicks < 1000)
        {
            new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
            tick++;
            poseTicks++;
        }

        // The 61-step delay truncates to 40 simulation ticks.
        Assert.Equal(40, poseTicks);
    }

    /// <summary>
    /// Carries a running pose and its schedule through a snapshot unchanged.
    /// </summary>
    [Fact]
    public void IdleBehaviorSurvivesASnapshot()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        UnitDefinition definition = UnitDefinitionCatalog.Get(MachineGunnerDefinitionId);
        var unit = new Infantry(
            TilePosition(10, 10),
            definition.MaximumHitPoints,
            1,
            MachineGunnerDefinitionId,
            definition.SpriteId);
        unit.RestorePersistentState(CreateId(1));
        state.Map.AddEntity(unit);

        for (int tick = 1; tick <= 20000 && !unit.IsPlayingIdlePose; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.True(unit.IsPlayingIdlePose, "The unit must reach its idle pose.");

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Infantry restoredUnit = restored.Map.Entities.OfType<Infantry>()
            .Single(candidate => candidate.Id == unit.Id);
        Assert.Equal(unit.IdlePoseKind, restoredUnit.IdlePoseKind);
        Assert.Equal(unit.IdlePoseElapsedTicks, restoredUnit.IdlePoseElapsedTicks);
        Assert.Equal(unit.NextIdleActionTick, restoredUnit.NextIdleActionTick);
        Assert.Equal(unit.RawAnimationSelector, restoredUnit.RawAnimationSelector);

        int snapshotTick = state.CurrentTick;
        for (int tick = snapshotTick + 1; tick <= snapshotTick + 400; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
        }

        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Takes every one of its choices when a unit is left standing long enough.
    /// </summary>
    /// <remarks>
    /// The turn and the pose are visible on the unit itself; the change of place is the third
    /// choice of a human infantry unit, whose tile has three free quarters next to it.
    /// </remarks>
    [Fact]
    public void AStandingUnitEventuallyTakesEveryChoice()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);

        bool turned = false;
        bool posed = false;
        bool changedPlace = false;
        byte angle = unit.BodyAngle;
        FixedVector2 position = unit.Position;
        for (int tick = 0; tick < 20000; tick++)
        {
            AdvanceTick(map, tick);
            posed |= unit.IsPlayingIdlePose;
            turned |= unit.BodyAngle != angle && !unit.IsPlayingIdlePose;
            changedPlace |= unit.Position != position;
            angle = unit.BodyAngle;
            position = unit.Position;

            // Every turn is one of the eight compass directions, and the pose faces south.
            Assert.Equal(0, unit.BodyAngle % 0x20);
        }

        Assert.True(turned, "The unit must turn.");
        Assert.True(posed, "The unit must pose.");
        Assert.True(changedPlace, "The unit must change its place inside its tile.");

        // Changing place ends on a sub-cell centre of the same tile.
        Assert.Equal(unit.Position, unit.Destination);
        Assert.Equal(new Point(10, 10), UnitNavigationGrid.GetCell(unit.Position));
    }

    /// <summary>
    /// Walks to the new sub-cell over several ticks instead of jumping there.
    /// </summary>
    [Fact]
    public void AChangeOfPlaceWalksToTheNewSubCell()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);

        int startTick = -1;
        FixedVector2 target = default;
        for (int tick = 0; tick < 20000 && startTick < 0; tick++)
        {
            AdvanceTick(map, tick);
            if (unit.Destination != unit.Position)
            {
                startTick = tick;
                target = unit.Destination;
            }
        }

        Assert.True(startTick >= 0, "The unit must start to change its place.");
        Assert.Equal(new Point(10, 10), UnitNavigationGrid.GetCell(target));
        Assert.True(UnitSubCell.IsAligned(target), "The target must be a sub-cell centre.");

        int walkingTicks = 0;
        for (int tick = startTick + 1; unit.Position != target; tick++)
        {
            Assert.True(walkingTicks < 200, "The unit must arrive at its new sub-cell.");
            AdvanceTick(map, tick);
            walkingTicks++;
            if (unit.Position != target)
            {
                Assert.NotEqual(FixedVector2.Zero, unit.Velocity);
            }
        }

        Assert.True(walkingTicks > 1, "The unit must walk instead of jumping.");
        Assert.Equal(target, unit.Destination);
        Assert.Empty(unit.NavigationPath);

        AdvanceTick(map, startTick + walkingTicks + 1);
        Assert.InRange(
            unit.NextIdleActionTick,
            startTick + walkingTicks + 2,
            startTick + walkingTicks + 2 + 171);
    }

    /// <summary>Falls back to the lowest free sub-cell when the drawn one is taken.</summary>
    [Fact]
    public void AChangeOfPlaceNeverEndsOnAnotherUnitsSubCell()
    {
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId,
            UnitSubCell.GetWorldPosition(new Point(10, 10), 0), 1);
        Infantry neighbour = AddInfantry(map, MachineGunnerDefinitionId,
            UnitSubCell.GetWorldPosition(new Point(10, 10), 1), 2);

        for (int tick = 0; tick < 20000; tick++)
        {
            AdvanceTick(map, tick);
            Assert.NotEqual(UnitSubCell.GetSlot(neighbour.Position), UnitSubCell.GetSlot(unit.Destination));
            Assert.NotEqual(UnitSubCell.GetSlot(unit.Position), UnitSubCell.GetSlot(neighbour.Destination));
        }

        Assert.Equal(new Point(10, 10), UnitNavigationGrid.GetCell(unit.Position));
        Assert.Equal(new Point(10, 10), UnitNavigationGrid.GetCell(neighbour.Position));
    }

    /// <summary>
    /// Pulls the neighbours of the same definition into a pose the Rocketeer started.
    /// </summary>
    [Fact]
    public void ARocketLauncherPullsItsNeighboursIntoTheSamePose()
    {
        var map = CreateMap(randomSeed: 1);
        Infantry first = AddInfantry(map, RocketLauncherDefinitionId, TilePosition(10, 10), 1);
        Infantry second = AddInfantry(map, RocketLauncherDefinitionId, TilePosition(11, 10), 2);
        Infantry third = AddInfantry(map, RocketLauncherDefinitionId, TilePosition(10, 11), 3);
        Infantry otherDefinition = AddInfantry(
            map,
            MachineGunnerDefinitionId,
            TilePosition(12, 10),
            4);
        Infantry outOfRange = AddInfantry(
            map,
            RocketLauncherDefinitionId,
            TilePosition(20, 20),
            5);

        Infantry[] rocketLaunchers = [first, second, third];
        int startedTogether = 0;
        for (int tick = 0; tick < 4000 && startedTogether < 2; tick++)
        {
            bool[] before = rocketLaunchers.Select(unit => unit.IsPlayingIdlePose).ToArray();
            AdvanceTick(map, tick);
            startedTogether = rocketLaunchers
                .Where((unit, index) => unit.IsPlayingIdlePose && !before[index])
                .Count();
        }

        Assert.True(startedTogether >= 2, "The pose must spread to a neighbour.");
        Assert.False(otherDefinition.IsPlayingIdlePose);
        Assert.False(outOfRange.IsPlayingIdlePose);
    }

    /// <summary>
    /// Leaves the death animation of a unit that dies while it poses untouched.
    /// </summary>
    /// <remarks>
    /// Both use the same direct selector on the entity. Clearing the pose the ordinary way
    /// would drop the death sequence that has just replaced it.
    /// </remarks>
    [Fact]
    public void ADyingUnitKeepsItsDeathAnimation()
    {
        const int DeathSelector = 0x5C;
        var map = CreateMap();
        Infantry unit = AddInfantry(map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);
        Assert.True(UnitIdleBehaviorCatalog.TryGet(
            MachineGunnerDefinitionId,
            out UnitIdleBehavior? behavior));

        unit.BeginIdlePose(behavior!.Pose!.Selector);
        unit.ApplyDamage(unit.HitPoints);
        unit.RawAnimationSelector = DeathSelector;
        new UnitIdleBehaviorSystem(map, currentTick: 100).AdvanceTick();

        Assert.True(unit.IsDestroyed);
        Assert.False(unit.IsPlayingIdlePose);
        Assert.Equal(DeathSelector, unit.RawAnimationSelector);
    }

    /// <summary>
    /// Carries the idle schedule and a running pose through a level document.
    /// </summary>
    [Fact]
    public void IdleBehaviorRoundTripsThroughACceDocument()
    {
        var level = new GameLevel(new GameMap(32, 32));
        level.AddPlayer(new GamePlayer(1, GameSpriteFaction.Remnants, 0));
        level.Map.AssignRandomSeed(4711);
        Infantry posing = AddInfantry(level.Map, MachineGunnerDefinitionId, TilePosition(10, 10), 1);
        Infantry scheduled = AddInfantry(level.Map, GrenadierDefinitionId, TilePosition(12, 10), 2);
        Infantry untouched = AddInfantry(level.Map, MachineGunnerDefinitionId, TilePosition(14, 10), 3);
        Assert.True(UnitIdleBehaviorCatalog.TryGet(
            MachineGunnerDefinitionId,
            out UnitIdleBehavior? behavior));

        posing.BeginIdlePose(behavior!.Pose!.Selector);
        posing.AdvanceIdlePose();
        posing.AdvanceIdlePose();
        posing.ScheduleIdleAction(4242);
        scheduled.ScheduleIdleAction(1234);

        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, 1);

        // A unit that has never been idle carries nothing, which keeps existing files unchanged.
        Assert.NotNull(document.Entities);
        EntityDocument untouchedDocument = document.Entities
            .Single(entity => entity.Id == untouched.Id);
        Assert.Null(untouchedDocument.IdleBehavior);

        string json = JsonSerializer.Serialize(document, GameLevelArchiveData.JsonOptions);
        LevelDocument restoredDocument = JsonSerializer.Deserialize<LevelDocument>(
            json,
            GameLevelArchiveData.JsonOptions)!;
        GameLevel restoredLevel = GameLevelArchiveData.CreateGameLevel(restoredDocument, 1);
        Infantry[] restored = restoredLevel.Map.Entities.OfType<Infantry>().ToArray();

        Infantry restoredPosing = restored.Single(unit => unit.Id == posing.Id);
        Assert.Equal(UnitIdlePoseKind.Pose, restoredPosing.IdlePoseKind);
        Assert.Equal(2, restoredPosing.IdlePoseElapsedTicks);
        Assert.Equal(4242, restoredPosing.NextIdleActionTick);
        Assert.Equal(behavior.Pose.Selector, restoredPosing.RawAnimationSelector);

        Infantry restoredScheduled = restored.Single(unit => unit.Id == scheduled.Id);
        Assert.Equal(1234, restoredScheduled.NextIdleActionTick);
        Assert.Equal(UnitIdlePoseKind.None, restoredScheduled.IdlePoseKind);

        Infantry restoredUntouched = restored.Single(unit => unit.Id == untouched.Id);
        Assert.Equal(0, restoredUntouched.NextIdleActionTick);
        Assert.Equal(UnitIdlePoseKind.None, restoredUntouched.IdlePoseKind);
    }

    /// <summary>
    /// Advances movement and idle behaviour once, in the order of the simulation tick.
    /// </summary>
    /// <param name="map">The map holding the units.</param>
    /// <param name="tick">The completed simulation tick.</param>
    private static void AdvanceTick(GameMap map, int tick)
    {
        new UnitMovementSystem(map).AdvanceTick();
        new UnitIdleBehaviorSystem(map, tick).AdvanceTick();
    }

    /// <summary>
    /// Creates a seeded map, without which no entity owns a random stream.
    /// </summary>
    /// <param name="randomSeed">The match seed every entity stream is derived from.</param>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap(int randomSeed = 4711)
    {
        var map = new GameMap(32, 32);
        map.AssignRandomSeed(randomSeed);
        return map;
    }

    /// <summary>
    /// Adds one infantry unit with a deterministic identity to a map.
    /// </summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="position">The world position.</param>
    /// <param name="idValue">The distinguishing identifier value.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddInfantry(
        GameMap map,
        int definitionId,
        FixedVector2 position,
        int idValue)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var unit = new Infantry(
            position,
            definition.MaximumHitPoints,
            1,
            definitionId,
            definition.SpriteId);
        unit.RestorePersistentState(CreateId(idValue));
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Returns the top-left world position of one map tile.</summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>Creates a deterministic non-empty identifier from a small integer.</summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 9;
        return new Guid(bytes);
    }
}
