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

using GameApp.Audio;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Combat.Destruction;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies presentation-only detection of confirmed gameplay sound events.
/// </summary>
public sealed class GameplaySoundEventObserverTests
{
    /// <summary>Minimum interval between attack warnings for one building.</summary>
    private const int AttackWarningLockoutTicks = 2000;

    /// <summary>
    /// Detects construction, completion, recycling, and destruction for the local player only.
    /// </summary>
    [Fact]
    public void ObserverDetectsLocalStructureTransitions()
    {
        LockstepGameState state = CreateState();
        var observer = new GameplaySoundEventObserver();
        var buildings = new BuildingSystem(state.Map);
        observer.Reset(state, localPlayerId: 1);

        StructureEntity local = buildings.StartDirectConstruction(
            Guid.NewGuid(),
            definitionId: 116,
            FixedVector2.FromPixels(4 * MapTile.WidthInPixels, 4 * MapTile.HeightInPixels),
            ownerId: 1);
        buildings.StartDirectConstruction(
            Guid.NewGuid(),
            definitionId: 115,
            FixedVector2.FromPixels(8 * MapTile.WidthInPixels, 4 * MapTile.HeightInPixels),
            ownerId: 2);

        AssertKinds(
            observer.Observe(state, 1),
            GameplaySoundEventKind.ConstructionStarted);

        int constructionDuration = BuildingDefinitionCatalog.Get(
            local.DefinitionId).ConstructionDurationTicks;
        for (int tick = 0; tick < constructionDuration; tick++)
        {
            buildings.AdvanceTick();
        }

        AssertKinds(
            observer.Observe(state, 1),
            GameplaySoundEventKind.BuildingCompleted);

        buildings.StartRecycling(local.Id);
        AssertKinds(
            observer.Observe(state, 1),
            GameplaySoundEventKind.BuildingRecycled);

        Building target = AddOperationalBuilding(state.Map, definitionId: 75, ownerId: 1, x: 12);
        observer.Observe(state, 1);
        buildings.ApplyDamage(target.Id, target.MaximumHitPoints);
        new DestructionSystem(state.Map, new DamageResolver(state.Map))
            .AdvanceTick(new CombatTickIndex(state.Map));
        AssertKinds(
            observer.Observe(state, 1),
            GameplaySoundEventKind.BuildingDestroyed,
            GameplaySoundEventKind.Destruction);
    }

    /// <summary>
    /// Announces faction messages globally and world events at their position.
    /// </summary>
    [Fact]
    public void FactionMessagesAreGlobalAndWorldEventsArePositional()
    {
        LockstepGameState state = CreateState();
        var observer = new GameplaySoundEventObserver();
        var buildings = new BuildingSystem(state.Map);
        observer.Reset(state, localPlayerId: 1);

        StructureEntity local = buildings.StartDirectConstruction(
            Guid.NewGuid(),
            definitionId: 116,
            FixedVector2.FromPixels(4 * MapTile.WidthInPixels, 4 * MapTile.HeightInPixels),
            ownerId: 1);
        AssertAllGlobal(observer.Observe(state, 1));

        int constructionDuration = BuildingDefinitionCatalog.Get(
            local.DefinitionId).ConstructionDurationTicks;
        for (int tick = 0; tick < constructionDuration; tick++)
        {
            buildings.AdvanceTick();
        }

        AssertAllGlobal(observer.Observe(state, 1));

        buildings.StartRecycling(local.Id);
        AssertAllGlobal(observer.Observe(state, 1));

        Building target = AddOperationalBuilding(state.Map, definitionId: 75, ownerId: 1, x: 12);
        observer.Observe(state, 1);
        buildings.ApplyDamage(target.Id, target.MaximumHitPoints);
        new DestructionSystem(state.Map, new DamageResolver(state.Map))
            .AdvanceTick(new CombatTickIndex(state.Map));

        IReadOnlyList<GameplaySoundEvent> destruction = observer.Observe(state, 1);
        Assert.Null(
            destruction.Single(soundEvent =>
                soundEvent.Kind == GameplaySoundEventKind.BuildingDestroyed).WorldPosition);
        Assert.NotNull(
            destruction.Single(soundEvent =>
                soundEvent.Kind == GameplaySoundEventKind.Destruction).WorldPosition);
    }

    /// <summary>
    /// Asserts that no observed event asks for camera-relative playback.
    /// </summary>
    /// <param name="events">The observed events, which must not be empty.</param>
    private static void AssertAllGlobal(IReadOnlyList<GameplaySoundEvent> events)
    {
        Assert.NotEmpty(events);
        Assert.All(events, soundEvent => Assert.Null(soundEvent.WorldPosition));
    }

    /// <summary>
    /// Warns once per lockout period that an own building is taking damage.
    /// </summary>
    [Fact]
    public void ObserverWarnsAboutAnAttackedBuildingOncePerLockout()
    {
        LockstepGameState state = CreateState();
        var buildings = new BuildingSystem(state.Map);
        Building own = AddOperationalBuilding(state.Map, definitionId: 75, ownerId: 1, x: 2);
        Building foreign = AddOperationalBuilding(state.Map, definitionId: 75, ownerId: 2, x: 8);
        var observer = new GameplaySoundEventObserver();
        observer.Reset(state, localPlayerId: 1);

        buildings.ApplyDamage(own.Id, 100);
        buildings.ApplyDamage(foreign.Id, 100);
        GameplaySoundEvent warning = Assert.Single(observer.Observe(state, 1));
        Assert.Equal(GameplaySoundEventKind.BuildingAttacked, warning.Kind);
        Assert.False(warning.IsOilExtractor);

        // Warnings play as global announcements.
        Assert.Null(warning.WorldPosition);

        buildings.ApplyDamage(own.Id, 100);
        Assert.Empty(observer.Observe(state, 1));

        for (int tick = 1; tick <= AttackWarningLockoutTicks; tick++)
        {
            state.ApplyTick(tick, []);
        }

        observer.Observe(state, 1);
        buildings.ApplyDamage(own.Id, 100);
        Assert.Equal(
            GameplaySoundEventKind.BuildingAttacked,
            Assert.Single(observer.Observe(state, 1)).Kind);
    }

    /// <summary>
    /// Selects the separate warning of the oil-extractor building type.
    /// </summary>
    [Fact]
    public void ObserverMarksAnAttackedOilExtractor()
    {
        LockstepGameState state = CreateState();
        var buildings = new BuildingSystem(state.Map);
        Building extractor = AddOperationalBuilding(state.Map, definitionId: 87, ownerId: 1, x: 2);
        var observer = new GameplaySoundEventObserver();
        observer.Reset(state, localPlayerId: 1);

        buildings.ApplyDamage(extractor.Id, 100);
        GameplaySoundEvent warning = Assert.Single(observer.Observe(state, 1));
        Assert.Equal(GameplaySoundEventKind.BuildingAttacked, warning.Kind);
        Assert.True(warning.IsOilExtractor);
    }

    /// <summary>
    /// Reports an almost exhausted source when a loading cycle starts, and its exhaustion.
    /// </summary>
    [Fact]
    public void ObserverReportsLowAndExhaustedOilSources()
    {
        LockstepGameState state = CreateState();
        Building extractor = AddOperationalBuilding(state.Map, definitionId: 87, ownerId: 1, x: 2);
        extractor.RestoreOilState(oilContent: 1500, isOilUnlimited: false);
        Vehicle tanker = AddTanker(state.Map, ownerId: 1, extractor.Id);
        var observer = new GameplaySoundEventObserver();
        observer.Reset(state, localPlayerId: 1);

        tanker.BeginTankerLoading();
        GameplaySoundEvent low = Assert.Single(observer.Observe(state, 1));
        Assert.Equal(GameplaySoundEventKind.ResourceLow, low.Kind);
        Assert.Null(low.WorldPosition);

        // A running cycle repeats nothing until the source is empty.
        extractor.ExtractOil(500);
        Assert.Empty(observer.Observe(state, 1));

        extractor.ExtractOil(1000);
        GameplaySoundEvent depleted = Assert.Single(observer.Observe(state, 1));
        Assert.Equal(GameplaySoundEventKind.ResourceDepleted, depleted.Kind);
        Assert.Null(depleted.WorldPosition);

        Assert.Empty(observer.Observe(state, 1));
    }

    /// <summary>
    /// Keeps a well-filled source silent when a loading cycle starts.
    /// </summary>
    [Fact]
    public void ObserverKeepsAFilledOilSourceSilent()
    {
        LockstepGameState state = CreateState();
        Building extractor = AddOperationalBuilding(state.Map, definitionId: 87, ownerId: 1, x: 2);
        extractor.RestoreOilState(oilContent: 2000, isOilUnlimited: false);
        Vehicle tanker = AddTanker(state.Map, ownerId: 1, extractor.Id);
        var observer = new GameplaySoundEventObserver();
        observer.Reset(state, localPlayerId: 1);

        tanker.BeginTankerLoading();
        Assert.Empty(observer.Observe(state, 1));
    }

    /// <summary>
    /// Detects research start, pause, resume, and completion without observing simulation internals.
    /// </summary>
    [Fact]
    public void ObserverDetectsResearchTransitions()
    {
        LockstepGameState state = CreateState(resources: 1000);
        Building target = AddOperationalBuilding(state.Map, definitionId: 75, ownerId: 1, x: 2);
        Building research = AddOperationalBuilding(state.Map, definitionId: 99, ownerId: 1, x: 8);
        var observer = new GameplaySoundEventObserver();
        observer.Reset(state, localPlayerId: 1);

        ProductionOrder order = state.Production.StartBuildingUpgrade(
            Guid.NewGuid(),
            playerId: 1,
            research.Id,
            target.Id);
        AssertKinds(
            observer.Observe(state, 1),
            GameplaySoundEventKind.ResearchStarted);

        state.Production.PauseBuildingUpgrade(order.Id, playerId: 1);
        AssertKinds(
            observer.Observe(state, 1),
            GameplaySoundEventKind.ResearchPaused);

        state.Production.StartBuildingUpgrade(
            Guid.NewGuid(),
            playerId: 1,
            research.Id,
            target.Id);
        AssertKinds(
            observer.Observe(state, 1),
            GameplaySoundEventKind.ResearchStarted);

        for (int tick = 0; tick < 600 && state.Production.Orders.Count > 0; tick++)
        {
            state.Production.AdvanceTick();
        }

        Assert.Empty(state.Production.Orders);
        AssertKinds(
            observer.Observe(state, 1),
            GameplaySoundEventKind.ResearchCompleted);
    }

    /// <summary>
    /// Establishes a baseline without replaying sounds after a state or snapshot replacement.
    /// </summary>
    [Fact]
    public void ResetAndStateReplacementDoNotReplayExistingState()
    {
        LockstepGameState first = CreateState();
        AddOperationalBuilding(first.Map, definitionId: 75, ownerId: 1, x: 2);
        var observer = new GameplaySoundEventObserver();

        observer.Reset(first, localPlayerId: 1);
        Assert.Empty(observer.Observe(first, 1));

        LockstepGameState replacement = CreateState();
        AddOperationalBuilding(replacement.Map, definitionId: 75, ownerId: 1, x: 2);
        Assert.Empty(observer.Observe(replacement, 1));
    }

    /// <summary>
    /// Reports both switching sounds of an energy fence arc.
    /// </summary>
    [Fact]
    public void ObserverDetectsFenceArcsSwitchingOnAndOff()
    {
        LockstepGameState state = CreateState();
        var observer = new GameplaySoundEventObserver();
        Fence left = AddPylon(state.Map, column: 2, row: 5);
        AddPylon(state.Map, column: 6, row: 5);
        Infantry passenger = AddInfantry(state.Map, ownerId: 1, column: 4, row: 5);

        var arcs = new FenceArcSystem(state.Map, new DamageResolver(state.Map));
        arcs.AdvanceTick(new CombatTickIndex(state.Map));
        observer.Reset(state, localPlayerId: 1);
        Assert.True(left.ArcToRight!.IsSuppressed);

        passenger.Position = FixedVector2.FromPixels(
            4 * MapTile.WidthInPixels,
            9 * MapTile.HeightInPixels);
        for (int tick = 0; tick < FenceArc.RearmDelayTicks; tick++)
        {
            arcs.AdvanceTick(new CombatTickIndex(state.Map));
        }

        GameplaySoundEvent switchedOn = Assert.Single(observer.Observe(state, 1));
        Assert.Equal(GameplaySoundEventKind.FenceArcSwitched, switchedOn.Kind);
        Assert.Equal(171, switchedOn.SoundId);

        AddInfantry(state.Map, ownerId: 1, column: 3, row: 5);
        arcs.AdvanceTick(new CombatTickIndex(state.Map));

        GameplaySoundEvent switchedOff = Assert.Single(observer.Observe(state, 1));
        Assert.Equal(GameplaySoundEventKind.FenceArcSwitched, switchedOff.Kind);
        Assert.Equal(172, switchedOff.SoundId);
    }

    /// <summary>
    /// Adds one completed energy barrier at a tile.
    /// </summary>
    /// <param name="map">The destination map.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The added pylon.</returns>
    private static Fence AddPylon(GameMap map, int column, int row)
    {
        var pylon = new Fence(
            FixedVector2.FromPixels(column * MapTile.WidthInPixels, row * MapTile.HeightInPixels),
            maximumHitPoints: 7500,
            ownerId: 1,
            definitionId: 118,
            spriteId: 250,
            FenceKind.EnergyBarrier);
        map.AddEntity(pylon);
        return pylon;
    }

    /// <summary>
    /// Adds one infantry unit at a tile.
    /// </summary>
    /// <param name="map">The destination map.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddInfantry(GameMap map, int ownerId, int column, int row)
    {
        var unit = new Infantry(
            FixedVector2.FromPixels(column * MapTile.WidthInPixels, row * MapTile.HeightInPixels),
            maximumHitPoints: 450,
            ownerId,
            definitionId: 6,
            spriteId: 212);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>
    /// Adds one tanker already routed into an oil extractor.
    /// </summary>
    /// <param name="map">The destination map.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="extractorId">The oil extractor the tanker docks at.</param>
    /// <returns>The added tanker.</returns>
    private static Vehicle AddTanker(GameMap map, int ownerId, Guid extractorId)
    {
        var tanker = new Vehicle(
            FixedVector2.FromPixels(2 * MapTile.WidthInPixels, 6 * MapTile.HeightInPixels),
            maximumHitPoints: 1500,
            ownerId,
            definitionId: 48,
            spriteId: 100);
        map.AddEntity(tanker);
        tanker.AssignTankerDockingRoute(
            TankerState.BackingIntoOilExtractor,
            extractorId,
            [tanker.Position]);
        return tanker;
    }

    /// <summary>
    /// Creates a two-player state on an empty buildable map.
    /// </summary>
    /// <param name="resources">The local player's initial resources.</param>
    /// <returns>The initialized state.</returns>
    private static LockstepGameState CreateState(int resources = 5000)
    {
        var players = new[]
        {
            new PlayerProductionState(1, GameSpriteFaction.Remnants, resources),
            new PlayerProductionState(2, GameSpriteFaction.Ashborn, resources),
        };
        LockstepGameState state = LockstepGameState.CreateInitialState(players, randomSeed: 42);
        var map = new GameMap(24, 16);
        state.AttachGameplayMap(map);
        return state;
    }

    /// <summary>
    /// Adds one intact operational catalog building at a non-overlapping location.
    /// </summary>
    /// <param name="map">The destination map.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="x">The horizontal tile coordinate.</param>
    /// <returns>The added building.</returns>
    private static Building AddOperationalBuilding(
        GameMap map,
        int definitionId,
        int ownerId,
        int x)
    {
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            FixedVector2.FromPixels(x * MapTile.WidthInPixels, 2 * MapTile.HeightInPixels),
            ownerId));
        Span<byte> idBytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(idBytes, definitionId);
        BitConverter.TryWriteBytes(idBytes[4..], ownerId);
        BitConverter.TryWriteBytes(idBytes[8..], x);
        idBytes[15] = 1;
        building.RestorePersistentState(new Guid(idBytes));
        map.AddEntity(building);
        return building;
    }

    /// <summary>
    /// Asserts the exact ordered semantic kinds in one observation.
    /// </summary>
    /// <param name="events">The observed events.</param>
    /// <param name="expectedKinds">The expected ordered kinds.</param>
    private static void AssertKinds(
        IReadOnlyList<GameplaySoundEvent> events,
        params GameplaySoundEventKind[] expectedKinds) =>
        Assert.Equal(expectedKinds, events.Select(soundEvent => soundEvent.Kind));
}
