/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Combat.Destruction;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the type-specific destruction state machines.</summary>
public sealed class DestructionSystemTests
{
    /// <summary>Destruction effects take their playback data from the built-in table.</summary>
    [Fact]
    public void DebrisUsesBuiltInAnimationTable()
    {
        var map = new GameMap(8, 8);
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(72),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1));
        map.AddEntity(building);

        uint randomState = Enumerable.Range(1, 10_000)
            .Select(value => (uint)value)
            .First(value => SelectsGeneralDebrisAnimation(value, animationIndex: 7));
        building.RestoreRandomState(randomState);

        new EffectFactory(map).AddBuildingSubExplosion(
            building,
            building.Position);

        VisualEffectEntity debris = Assert.Single(
            map.Entities.OfType<VisualEffectEntity>(),
            effect => effect.SpriteId == 21);
        (int expectedFrameCount, uint expectedTimingValue) =
            EffectAnimationTable.Get(21, 7);
        Assert.Equal(expectedFrameCount, debris.FrameCount);
        Assert.Equal(expectedTimingValue, debris.TimingValue);
        for (int tick = 0; tick < debris.DurationTicks; tick++)
        {
            debris.AdvanceTick();
            Assert.InRange(debris.FrameIndex, 0, expectedFrameCount - 1);
        }

        Assert.True(debris.IsComplete);
    }

    /// <summary>A selector inside a sequence resolves to its exact frame instead of its start.</summary>
    [Fact]
    public void RawMobdSelectorResolvesInsideSequence()
    {
        GameSpriteFrame[] frames = Enumerable.Range(0, 4)
            .Select(index => new GameSpriteFrame(
                index,
                new Rectangle(0, 0, 1, 1),
                0,
                0,
                [],
                [],
                GameSpritePaletteBinding.LpkDefault,
                ["test-palette"]))
            .ToArray();
        var animation = new GameSpriteAnimation(7, 0x100, 1U << 8, 0, frames);
        var sprite = new GameSprite(
            207,
            "death",
            GameSpriteCategory.Other,
            GameSpriteFaction.Remnants,
            [animation],
            [],
            frames.ToDictionary(frame => frame, _ => (ReadOnlyMemory<byte>)new byte[] { 0 }));

        (GameSpriteAnimation resolved, int startFrame) =
            GameSpriteSequenceResolver.Resolve(sprite, 0x108);

        Assert.Same(animation, resolved);
        Assert.Equal(2, startFrame);
    }

    /// <summary>Overlapping sequences prefer the highest valid offset and keep the first equal offset.</summary>
    [Fact]
    public void RawMobdSelectorUsesHighestContainingSequence()
    {
        GameSpriteFrame[] frames = Enumerable.Range(0, 4)
            .Select(index => new GameSpriteFrame(index, new Rectangle(0, 0, 1, 1), 0, 0,
                [], [], GameSpritePaletteBinding.LpkDefault, ["test-palette"]))
            .ToArray();
        var outer = new GameSpriteAnimation(1, 0x100, 1U << 8, 0, frames);
        var selected = new GameSpriteAnimation(2, 0x104, 1U << 8, 0, frames);
        var equalOffset = new GameSpriteAnimation(3, 0x104, 1U << 8, 0, frames);
        var misaligned = new GameSpriteAnimation(4, 0x107, 1U << 8, 0, frames);
        var sprite = new GameSprite(207, "overlapping", GameSpriteCategory.Other,
            GameSpriteFaction.Remnants, [outer, selected, misaligned, equalOffset], [],
            frames.ToDictionary(frame => frame, _ => (ReadOnlyMemory<byte>)new byte[] { 0 }));

        var resolved = GameSpriteSequenceResolver.Resolve(sprite, 0x108);

        Assert.Same(selected, resolved.Animation);
        Assert.Equal(1, resolved.StartFrameIndex);
        Assert.Throws<KeyNotFoundException>(() => GameSpriteSequenceResolver.Resolve(sprite, 0x200));
    }

    /// <summary>A normal infantry death retains the unit until its replacement sequence ends.</summary>
    [Fact]
    public void InfantryUsesReplacementSpriteBeforeRemoval()
    {
        LockstepGameState state = CreateState();
        Infantry infantry = AddUnit<Infantry>(state.Map, 6, ownerId: 1, 100, 100);
        new DamageResolver(state.Map).Apply(infantry, infantry.HitPoints);

        state.ApplyTick(1, []);

        Assert.Contains(infantry, state.Map.Entities);
        Assert.Equal(DestructionPhase.InfantryDeath, infantry.DestructionPhase);
        Assert.Equal(207, infantry.SpriteId);
        Assert.Equal(0x5C, infantry.RawAnimationSelector);
        Assert.InRange(infantry.DestructionSoundId, 133, 137);
        Assert.False(AttackEvaluator.IsAttackable(infantry, out _));

        for (int tick = 2; tick <= 12; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.DoesNotContain(infantry, state.Map.Entities);
    }

    /// <summary>A flame hit creates the overlay and completes six deterministic stagger steps.</summary>
    [Fact]
    public void FlameDeathUsesBurningIntermediateState()
    {
        LockstepGameState state = CreateState();
        Infantry infantry = AddUnit<Infantry>(state.Map, 7, ownerId: 2, 100, 100);
        var damage = new DamageResolver(state.Map);
        damage.Apply(
            infantry,
            infantry.HitPoints,
            new DamageSource(1, null, DamageCause.Weapon, WeaponFlags.FlameWeapon));

        state.ApplyTick(1, []);

        Assert.Equal(DestructionPhase.InfantryBurning, infantry.DestructionPhase);
        Assert.Contains(
            state.Map.Entities.OfType<VisualEffectEntity>(),
            effect => effect.SpriteId == 21 && effect.AnimationIndex == 15);

        for (int tick = 2; tick <= 13; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.Equal(DestructionPhase.InfantryDeath, infantry.DestructionPhase);
        Assert.Equal(54, infantry.SpriteId);
        Assert.Equal(0, infantry.RawAnimationSelector);
    }

    /// <summary>A ground vehicle creates exactly one initial explosion and one debris entity.</summary>
    [Fact]
    public void VehicleCreatesIndependentExplosionAndDebris()
    {
        LockstepGameState state = CreateState();
        Vehicle vehicle = AddUnit<Vehicle>(state.Map, 51, ownerId: 1, 160, 160);
        new DamageResolver(state.Map).Apply(vehicle, vehicle.HitPoints);

        state.ApplyTick(1, []);

        Assert.Contains(vehicle, state.Map.Entities);
        Assert.Equal(DestructionPhase.GroundUnitDeath, vehicle.DestructionPhase);
        VisualEffectEntity[] effects = state.Map.Entities.OfType<VisualEffectEntity>().ToArray();
        Assert.Equal(2, effects.Length);
        Assert.Single(effects, effect => effect.SpriteId == 5);
        Assert.Single(effects, effect => effect.SpriteId == 21);

        for (int tick = 2; tick <= 9; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.DoesNotContain(vehicle, state.Map.Entities);
        Assert.NotEmpty(state.Map.Entities.OfType<VisualEffectEntity>());
    }

    /// <summary>An airborne fighter applies crash damage and creates six explosion/debris pairs.</summary>
    [Fact]
    public void AirborneAircraftCreatesSixCrashEvents()
    {
        LockstepGameState state = CreateState();
        Aircraft aircraft = AddUnit<Aircraft>(state.Map, 124, ownerId: 2, 240, 240);
        aircraft.RestoreFlightState(
            AircraftFlightState.Flying,
            Fixed64.FromInt32(32),
            flightStateElapsedTicks: 0);
        Infantry victim = AddUnit<Infantry>(state.Map, 6, ownerId: 1, 250, 240);
        new DamageResolver(state.Map).Apply(aircraft, aircraft.HitPoints);

        var observedEffects = new HashSet<Guid>();
        for (int tick = 1; tick <= 40; tick++)
        {
            state.ApplyTick(tick, []);
            observedEffects.UnionWith(state.Map.Entities
                .OfType<VisualEffectEntity>()
                .Where(effect => effect.SpriteId is 5 or 21)
                .Select(effect => effect.Id));
        }

        Assert.True(victim.HitPoints < victim.MaximumHitPoints);
        Assert.Equal(12, observedEffects.Count);
        Assert.Empty(state.Map.Entities.OfType<FallingAircraftWreckEntity>());
    }

    /// <summary>A normal building produces its main pair and eight sub-explosion pairs.</summary>
    [Fact]
    public void BuildingCreatesMainAndEightSubExplosionPairs()
    {
        LockstepGameState state = CreateState();
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(72),
            FixedVector2.FromPixels(320, 320),
            ownerId: 1));
        state.Map.AddEntity(building);
        new DamageResolver(state.Map).Apply(building, building.HitPoints);

        var observedEffects = new Dictionary<Guid, VisualEffectEntity>();
        for (int tick = 1; tick <= 64; tick++)
        {
            state.ApplyTick(tick, []);
            foreach (VisualEffectEntity effect in state.Map.Entities.OfType<VisualEffectEntity>())
            {
                observedEffects.TryAdd(effect.Id, effect);
            }
        }

        Assert.Equal(18, observedEffects.Count);
        Assert.Single(observedEffects.Values, effect => effect.SoundId == 147);
        Assert.Equal(8, observedEffects.Values.Count(effect => effect.SoundId == 150));
        Assert.DoesNotContain(building, state.Map.Entities);
    }

    /// <summary>A snapshot taken during destruction continues with the same canonical state.</summary>
    [Fact]
    public void ActiveDestructionSurvivesSnapshotRoundTrip()
    {
        LockstepGameState state = CreateState();
        Vehicle vehicle = AddUnit<Vehicle>(state.Map, 54, ownerId: 1, 160, 160);
        new DamageResolver(state.Map).Apply(vehicle, vehicle.HitPoints);
        state.ApplyTick(1, []);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        Vehicle restoredVehicle = Assert.Single(restored.Map.Entities.OfType<Vehicle>());
        Assert.Equal(DestructionPhase.GroundUnitDeath, restoredVehicle.DestructionPhase);
        Assert.Equal(vehicle.EffectSequence, restoredVehicle.EffectSequence);
    }

    /// <summary>Destroying a container recursively starts one independent path per passenger.</summary>
    [Fact]
    public void ContainerDeathRecursivelyDestroysPassengers()
    {
        LockstepGameState state = CreateState();
        Vehicle transport = AddUnit<Vehicle>(state.Map, 55, ownerId: 1, 160, 160);
        Infantry passenger = AddUnit<Infantry>(state.Map, 6, ownerId: 1, 160, 160);
        Infantry nestedPassenger = AddUnit<Infantry>(state.Map, 7, ownerId: 1, 160, 160);
        passenger.SetContainerEntityId(transport.Id);
        nestedPassenger.SetContainerEntityId(passenger.Id);

        new DamageResolver(state.Map).Apply(transport, transport.HitPoints);
        state.ApplyTick(1, []);

        Assert.True(transport.IsDestroyed);
        Assert.True(passenger.IsDestroyed);
        Assert.True(nestedPassenger.IsDestroyed);
        Assert.Null(passenger.ContainerEntityId);
        Assert.Null(nestedPassenger.ContainerEntityId);
        Assert.NotEqual(DestructionPhase.Pending, transport.DestructionPhase);
        Assert.NotEqual(DestructionPhase.Pending, passenger.DestructionPhase);
        Assert.NotEqual(DestructionPhase.Pending, nestedPassenger.DestructionPhase);
    }

    /// <summary>An armed suicide animation retains its target and clock in a snapshot.</summary>
    [Fact]
    public void SuicidePreparationSurvivesSnapshotRoundTrip()
    {
        LockstepGameState state = CreateState();
        Infantry suicide = AddUnit<Infantry>(state.Map, 24, ownerId: 1, 160, 160);
        Infantry target = AddUnit<Infantry>(state.Map, 7, ownerId: 2, 190, 160);
        suicide.AssignAction(GameCoreLib.Actions.UnitActionKind.Attack, target.Id, target.Position);
        state.ApplyTick(1, []);
        state.ApplyTick(2, []);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Infantry restoredSuicide = restored.Map.Entities
            .OfType<Infantry>()
            .Single(unit => unit.DefinitionId == 24);
        Assert.True(restoredSuicide.IsPreparingSuicide);
        Assert.Equal(suicide.SuicidePreparationElapsedTicks, restoredSuicide.SuicidePreparationElapsedTicks);
        Assert.Equal(suicide.SuicideWeaponId, restoredSuicide.SuicideWeaponId);
        Assert.Equal(suicide.SuicideTargetPosition, restoredSuicide.SuicideTargetPosition);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>A finished sequence is left alone until its owning system removes it.</summary>
    /// <remarks>
    /// A destroyed structure stays on the map after its sequence completes, because the building
    /// lifecycle rather than this system removes it. Advancing the tick again in that window must
    /// stay a no-op instead of tripping the unsupported-phase guard.
    /// </remarks>
    [Fact]
    public void CompletedStructureSurvivesFurtherDestructionTicks()
    {
        var map = new GameMap(32, 32);
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(72),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1));
        map.AddEntity(building);

        var damage = new DamageResolver(map);
        damage.Apply(building, building.HitPoints);
        var destruction = new DestructionSystem(map, damage);
        for (int tick = 0; tick < 40; tick++)
        {
            destruction.AdvanceTick(new CombatTickIndex(map));
        }

        Assert.Equal(DestructionPhase.Complete, building.DestructionPhase);
        Assert.Contains(building, map.Entities);

        destruction.AdvanceTick(new CombatTickIndex(map));

        Assert.Equal(DestructionPhase.Complete, building.DestructionPhase);
        Assert.Contains(building, map.Entities);
    }

    /// <summary>A dying unit stops occupying the cell a factory would spawn into.</summary>
    [Fact]
    public void DestroyedUnitStopsBlockingSpawnPositions()
    {
        var map = new GameMap(32, 32);
        UnitDefinition definition = UnitDefinitionCatalog.Get(51);
        var sourceBounds = new Rectangle(8, 8, 2, 2);
        var resolver = new UnitSpawnPositionResolver(map);

        FixedVector2 freePosition = Assert.IsType<FixedVector2>(
            resolver.FindNearestFreePosition(definition, sourceBounds));

        var blocker = new Vehicle(
            freePosition,
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        map.AddEntity(blocker);

        Assert.NotEqual(
            freePosition,
            resolver.FindNearestFreePosition(definition, sourceBounds));

        new DamageResolver(map).Apply(blocker, blocker.HitPoints);

        Assert.True(blocker.IsDestroyed);
        Assert.Contains(blocker, map.Entities);
        Assert.Equal(
            freePosition,
            resolver.FindNearestFreePosition(definition, sourceBounds));
    }

    /// <summary>Advancing building state never advances the destruction simulation.</summary>
    /// <remarks>
    /// A match tick runs the destruction system once, from combat. If the building tick ran it
    /// again, every sequence would advance twice: wrecks would fall at double speed and their
    /// effects and crash damage would arrive twice.
    /// </remarks>
    [Fact]
    public void BuildingTickDoesNotAdvanceDestructionSequences()
    {
        var map = new GameMap(32, 32);
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(72),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1));
        map.AddEntity(building);
        var buildings = new BuildingSystem(map);

        buildings.ApplyDamage(building.Id, building.MaximumHitPoints);

        Assert.Equal(StructureState.Destroying, building.State);
        Assert.Equal(DestructionPhase.Pending, building.DestructionPhase);

        for (int tick = 0; tick < 40; tick++)
        {
            buildings.AdvanceTick();
        }

        Assert.Equal(DestructionPhase.Pending, building.DestructionPhase);
        Assert.Equal(0, building.DestructionElapsedTicks);
        Assert.Contains(building, map.Entities);
        Assert.Empty(map.Entities.OfType<VisualEffectEntity>());
    }

    /// <summary>A structure death carries the cause of the hit that caused it.</summary>
    /// <remarks>
    /// The building system used to start the sequence itself with a hardcoded cause and a second
    /// damage resolver that knew neither the players nor the teams. Routing it through the
    /// resolver that owns the tick keeps the real source attached.
    /// </remarks>
    [Fact]
    public void StructureDeathKeepsTheCauseOfTheLethalHit()
    {
        var map = new GameMap(32, 32);
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(72),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1));
        map.AddEntity(building);

        new DamageResolver(map).Apply(
            building,
            building.HitPoints,
            new DamageSource(2, null, DamageCause.Weapon, WeaponFlags.FlameWeapon));

        Assert.True(building.IsDestroyed);
        Assert.Equal(EntityDeathCause.Burning, building.DeathCause);
    }

    /// <summary>A committed suicide unit cannot be walked away from its charge.</summary>
    [Fact]
    public void SuicidePreparationIgnoresLaterMovementOrders()
    {
        LockstepGameState state = CreateState();
        Infantry suicide = AddUnit<Infantry>(state.Map, 24, ownerId: 1, 160, 160);
        Infantry target = AddUnit<Infantry>(state.Map, 6, ownerId: 2, 190, 160);
        suicide.AssignAction(GameCoreLib.Actions.UnitActionKind.Attack, target.Id, target.Position);

        state.ApplyTick(1, []);

        Assert.True(suicide.IsPreparingSuicide);
        FixedVector2 armedPosition = suicide.Position;

        suicide.AssignDestination(FixedVector2.FromPixels(600, 600));
        state.ApplyTick(2, []);
        state.ApplyTick(3, []);

        Assert.Equal(armedPosition, suicide.Position);
        Assert.True(suicide.IsPreparingSuicide);
    }

    /// <summary>A wreck keeping its horizontal velocity never drifts off the map.</summary>
    [Fact]
    public void FallingWreckStaysInsideTheMap()
    {
        LockstepGameState state = CreateState();
        Aircraft doomed = AddUnit<Aircraft>(state.Map, 124, ownerId: 1, 1000, 1000);
        doomed.EnterFlightState(AircraftFlightState.Flying);
        doomed.Height = AircraftFlightRules.CruiseHeight;
        doomed.RestoreMovementState(
            doomed.Position,
            FixedVector2.FromPixels(40, 40),
            [],
            blockedMovementTicks: 0);
        new DamageResolver(state.Map).Apply(doomed, doomed.HitPoints);

        long maximumX = Fixed64.FromInt32(state.Map.WidthInPixels).RawValue - 1;
        long maximumY = Fixed64.FromInt32(state.Map.HeightInPixels).RawValue - 1;
        var observedWrecks = new HashSet<Guid>();
        for (int tick = 1; tick <= 24; tick++)
        {
            state.ApplyTick(tick, []);
            foreach (FallingAircraftWreckEntity wreck in state.Map.Entities
                .OfType<FallingAircraftWreckEntity>())
            {
                observedWrecks.Add(wreck.Id);
                Assert.InRange(wreck.Position.X.RawValue, 0L, maximumX);
                Assert.InRange(wreck.Position.Y.RawValue, 0L, maximumY);
            }
        }

        Assert.Single(observedWrecks);
    }

    /// <summary>A wreck keeps the horizontal velocity the aircraft was shot down with.</summary>
    /// <remarks>
    /// Releasing the unit's movement state clears its velocity, so the wreck has to be built
    /// before that happens or it would drop straight down instead of carrying on.
    /// </remarks>
    [Fact]
    public void WreckInheritsTheVelocityOfTheAircraft()
    {
        LockstepGameState state = CreateState();
        Aircraft doomed = AddUnit<Aircraft>(state.Map, 124, ownerId: 1, 320, 320);
        doomed.EnterFlightState(AircraftFlightState.Flying);
        doomed.Height = AircraftFlightRules.CruiseHeight;
        FixedVector2 velocity = FixedVector2.FromPixels(3, 0);
        doomed.RestoreMovementState(doomed.Position, velocity, [], blockedMovementTicks: 0);
        new DamageResolver(state.Map).Apply(doomed, doomed.HitPoints);

        state.ApplyTick(1, []);

        FallingAircraftWreckEntity wreck = Assert.Single(
            state.Map.Entities.OfType<FallingAircraftWreckEntity>());
        Assert.Equal(velocity, wreck.HorizontalVelocity);

        FixedVector2 startPosition = wreck.Position;
        state.ApplyTick(2, []);

        Assert.Equal(startPosition.X + velocity.X, wreck.Position.X);
    }

    /// <summary>A structure killed mid-tick starts its event schedule at tick zero.</summary>
    /// <remarks>
    /// Damage can land before the destruction system classifies this tick's entities, so a
    /// structure must still be waiting for initialization at that point. Starting the sequence
    /// inside the damage call would put it in the running set instead, and its first advance
    /// would consume the tick its schedule counts from.
    /// </remarks>
    [Fact]
    public void StructureKilledMidTickStartsItsScheduleAtZero()
    {
        var map = new GameMap(32, 32);
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(72),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1));
        map.AddEntity(building);
        var damage = new DamageResolver(map);

        damage.Apply(building, building.HitPoints);

        Assert.Equal(DestructionPhase.Pending, building.DestructionPhase);

        new DestructionSystem(map, damage).AdvanceTick(new CombatTickIndex(map));

        Assert.Equal(DestructionPhase.StructureDeath, building.DestructionPhase);
        Assert.Equal(0, building.DestructionElapsedTicks);
        Assert.Equal(8, building.DestructionEventTicks.Count);
    }

    /// <summary>The preparation catalog reports definitions without a recovered sequence.</summary>
    /// <remarks>
    /// The self-destruct path degrades to an immediate detonation for anything the weapon table
    /// may name beyond the three recovered units, so the lookup must report absence rather than
    /// throw.
    /// </remarks>
    [Fact]
    public void SuicidePreparationCatalogReportsMissingDefinitions()
    {
        Assert.True(SuicidePreparationCatalog.TryGet(24, out int selector, out int durationTicks));
        Assert.Equal(0x168, selector);
        Assert.Equal(12, durationTicks);

        Assert.False(SuicidePreparationCatalog.TryGet(6, out selector, out durationTicks));
        Assert.Equal(-1, selector);
        Assert.Equal(0, durationTicks);
    }

    /// <summary>Creates a seeded two-player state with a gameplay map.</summary>
    private static LockstepGameState CreateState()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 20260823);
        var map = new GameMap(32, 32);
        state.AttachGameplayMap(map);
        return state;
    }

    /// <summary>Creates and adds one catalog unit of the requested runtime type.</summary>
    private static T AddUnit<T>(
        GameMap map,
        int definitionId,
        int ownerId,
        int x,
        int y)
        where T : MobileEntity
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        MobileEntity entity = definition.Kind switch
        {
            ProductionProductKind.Infantry => new Infantry(
                FixedVector2.FromPixels(x, y),
                definition.MaximumHitPoints,
                ownerId,
                definitionId,
                definition.SpriteId),
            ProductionProductKind.Vehicle => new Vehicle(
                FixedVector2.FromPixels(x, y),
                definition.MaximumHitPoints,
                ownerId,
                definitionId,
                definition.SpriteId),
            ProductionProductKind.Aircraft => new Aircraft(
                FixedVector2.FromPixels(x, y),
                definition.MaximumHitPoints,
                ownerId,
                definitionId,
                definition.SpriteId),
            _ => throw new InvalidOperationException(),
        };
        map.AddEntity(entity);
        return Assert.IsType<T>(entity);
    }

    /// <summary>Checks whether a random stream selects a requested general debris animation.</summary>
    /// <param name="randomState">The candidate raw random state.</param>
    /// <param name="animationIndex">The requested general debris animation.</param>
    /// <returns>Whether the sub-explosion draws the requested animation.</returns>
    private static bool SelectsGeneralDebrisAnimation(uint randomState, int animationIndex)
    {
        var random = new DeterministicRandom(randomState);
        _ = random.NextBelow(2);
        return random.NextBelow(2) == 0 && random.NextBelow(8) == animationIndex;
    }
}
