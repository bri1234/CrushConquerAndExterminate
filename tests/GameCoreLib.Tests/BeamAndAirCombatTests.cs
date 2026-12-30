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
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies beams, bombs, flames, suicide charges, bolts, and the air domain rules.
/// </summary>
public sealed class BeamAndAirCombatTests
{
    /// <summary>The Remnants machine gunner, used as a generic victim.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Mechanoids lightning generator, a beam tower with colour style two.</summary>
    private const int LightningGeneratorDefinitionId = 114;

    /// <summary>The Remnants anti-air tower.</summary>
    private const int FlakTowerDefinitionId = 109;

    /// <summary>The Remnants guard cannon, a ground-only direct-fire tower.</summary>
    private const int GuardCannonDefinitionId = 103;

    /// <summary>The Remnants flamethrower infantry.</summary>
    private const int FlamethrowerDefinitionId = 12;

    /// <summary>The Remnants suicide bomber.</summary>
    private const int KamikazeDefinitionId = 24;

    /// <summary>The Remnants fighter, used as an airborne target.</summary>
    private const int FighterDefinitionId = 124;

    /// <summary>The Ashborn scourge demon, whose weapon emits a procedural wave.</summary>
    private const int ScourgeDemonDefinitionId = 27;

    /// <summary>
    /// Builds a short bolt from four nodes and a long one from ten.
    /// </summary>
    [Fact]
    public void BeamNodeCountFollowsTheShotDistance()
    {
        var map = CreateMap();
        Infantry shooter = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 100, pixelY: 100);

        FixedVector2 near = FixedVector2.FromPixels(140, 100);
        FixedVector2 far = FixedVector2.FromPixels(400, 100);

        Assert.Equal(
            BeamGeometry.ShortSegmentCount,
            BeamGeometry.CreateNodes(shooter, shooter.Position, near).Length);
        Assert.Equal(
            BeamGeometry.LongSegmentCount,
            BeamGeometry.CreateNodes(shooter, shooter.Position, far).Length);
    }

    /// <summary>
    /// Ends the bolt exactly on its target and keeps the kinks symmetric around the axis.
    /// </summary>
    [Fact]
    public void BeamNodesStayCentredOnTheAxisAndEndOnTheTarget()
    {
        var map = CreateMap();
        Infantry shooter = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 100, pixelY: 300);
        FixedVector2 target = FixedVector2.FromPixels(420, 300);

        long total = 0;
        int samples = 0;
        for (int shot = 0; shot < 200; shot++)
        {
            FixedVector2[] nodes = BeamGeometry.CreateNodes(shooter, shooter.Position, target);

            Assert.Equal(target, nodes[^1]);
            foreach (FixedVector2 node in nodes[..^1])
            {
                int offset = CombatGeometry.ToPixels(node.Y) - 300;
                Assert.InRange(offset, -8, 8);
                total += offset;
                samples++;
            }
        }

        Assert.True(samples > 0);
        Assert.InRange(Math.Abs(total) / (double)samples, 0.0, 0.5);
    }

    /// <summary>
    /// Fires a bolt in the weapon's colour and burns longer into a building.
    /// </summary>
    [Fact]
    public void ABeamTowerFiresAColouredBolt()
    {
        var map = CreateMap();
        StructureEntity generator = AddTower(
            map, LightningGeneratorDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 480, pixelY: 336);
        AimWeaponMountAt(generator, victim);
        var combat = new CombatSystem(map);

        CombatTestTiming.FireNext(combat, generator);

        BeamEffectEntity bolt = Assert.Single(map.Entities.OfType<BeamEffectEntity>());
        Assert.Equal(2, bolt.Style);
        Assert.Equal(BeamEffectEntity.DefaultDurationTicks, bolt.DurationTicks);
        Assert.True(victim.HitPoints < victim.MaximumHitPoints, "The bolt did no damage.");
        Assert.Empty(map.Entities.OfType<Projectile>());

        for (int tick = 0; tick < BeamEffectEntity.DefaultDurationTicks; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.Empty(map.Entities.OfType<BeamEffectEntity>());
    }

    /// <summary>
    /// Holds the bolt longer when it burns into a structure.
    /// </summary>
    [Fact]
    public void ABeamBurnsLongerIntoABuilding()
    {
        var map = CreateMap();
        StructureEntity generator = AddTower(
            map, LightningGeneratorDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        StructureEntity cannon = AddTower(map, GuardCannonDefinitionId, ownerId: 2, tileX: 16, tileY: 10);
        AimWeaponMountAt(generator, cannon);

        CombatTestTiming.FireNext(new CombatSystem(map), generator);

        BeamEffectEntity bolt = Assert.Single(map.Entities.OfType<BeamEffectEntity>());
        Assert.Equal(BeamEffectEntity.BuildingDurationTicks, bolt.DurationTicks);
    }

    /// <summary>Fly repeated passes over an ordered point without stopping or firing on the runway.</summary>
    [Theory]
    [InlineData(124)]
    [InlineData(125)]
    [InlineData(126)]
    public void AircraftAttackOnTheMove(int definitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 11);
        GameMap map = CreateMap();
        state.AttachGameplayMap(map);
        Aircraft aircraft = AddAircraft(map, definitionId, 178, 1, 300, 300);
        aircraft.RestoreFlightState(AircraftFlightState.Parked, Fixed64.Zero, 0);
        FixedVector2 target = FixedVector2.FromPixels(490, 300);
        aircraft.AssignGroundAttack(target);

        int passes = 0;
        bool outbound = false;
        for (int tick = 1; tick <= 360; tick++)
        {
            FixedVector2 previous = aircraft.Position;
            uint shots = aircraft.ShotSequence;
            state.ApplyTick(tick, []);
            if (aircraft.FlightState != AircraftFlightState.Flying)
            {
                Assert.Equal(0u, aircraft.ShotSequence);
                continue;
            }

            Assert.NotEqual(previous, aircraft.Position);
            int range = CombatGeometry.DistanceInPixels(aircraft.Position, target);
            if (aircraft.ShotSequence != shots)
            {
                Assert.InRange(range, 0, 256);
                if (!outbound)
                {
                    passes++;
                }
                outbound = true;
            }
            if (range > 110 && aircraft.Position.X > target.X && previous.X > aircraft.Position.X)
            {
                outbound = false;
            }
        }

        Assert.True(passes >= 2, $"Aircraft {definitionId} completed {passes} firing passes.");
    }

    /// <summary>A bomber that loses its target before the first drop returns with a full load.</summary>
    [Fact]
    public void BomberReturnsWhenTheTargetDisappearsDuringApproach()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 11);
        GameMap map = CreateMap();
        state.AttachGameplayMap(map);
        Aircraft bomber = AddBomber(map, 1, 300, 300);
        bomber.RestoreFlightState(AircraftFlightState.Parked, Fixed64.Zero, 0);
        FixedVector2 home = bomber.Position;
        Infantry target = AddUnit(map, GunnerDefinitionId, 2, 650, 300);
        bomber.AssignAction(UnitActionKind.Attack, target.Id, target.Position);

        int tick = 0;
        while (tick < 200 && CombatGeometry.DistanceInPixels(home, bomber.Position) < 100)
        {
            state.ApplyTick(++tick, []);
        }

        Assert.Equal(AircraftFlightState.Flying, bomber.FlightState);
        map.RemoveEntity(target);
        state.ApplyTick(++tick, []);
        Assert.True(bomber.Sortie!.Returning);
        while (tick < 500 && bomber.IsAirborne)
        {
            state.ApplyTick(++tick, []);
        }

        Assert.Equal(AircraftFlightState.Parked, bomber.FlightState);
        Assert.Equal(home, bomber.Position);
        Assert.Equal(0u, bomber.ShotSequence);
        Assert.False(bomber.Sortie.Unavailable);
    }

    /// <summary>All bombers make two separate passes, return, land and reload before flying again.</summary>
    [Theory]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(129)]
    public void BomberReturnsAfterTwoPasses(int definitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 11);
        GameMap map = CreateMap();
        state.AttachGameplayMap(map);
        Aircraft bomber = AddAircraft(map, definitionId, 178, 1, 320, 320);
        bomber.RestoreFlightState(AircraftFlightState.Parked, Fixed64.Zero, 0);
        FixedVector2 home = bomber.Position;
        FixedVector2 target = FixedVector2.FromPixels(590, 320);
        GameCommand attack = GameCommand.AttackGround(1, 1, bomber.Id, target);
        Assert.True(state.IsCommandValid(attack));
        var headings = new List<byte>();
        bool overTarget = false;
        int tick = 1;
        state.ApplyTick(tick, [attack]);
        while (tick < 800 && bomber.Sortie!.ReloadTicks == 0)
        {
            uint before = bomber.ShotSequence;
            state.ApplyTick(++tick, []);
            int distance = CombatGeometry.DistanceInPixels(bomber.Position, target);
            if (distance > 100)
            {
                overTarget = false;
            }

            if (bomber.ShotSequence != before)
            {
                Assert.Equal(AircraftFlightState.Flying, bomber.FlightState);
                Assert.InRange(distance, 0, 56);
                if (!overTarget)
                {
                    headings.Add(bomber.BodyAngle);
                    overTarget = true;
                }
            }

            if (before == 0 && bomber.ShotSequence != 0 || bomber.Sortie!.ReloadTicks == BomberSortie.ReloadDuration)
            {
                byte[] snapshot = GameStateSnapshotCodec.Serialize(state);
                state = GameStateSnapshotCodec.Deserialize(snapshot);
                Assert.Equal(snapshot, GameStateSnapshotCodec.Serialize(state));
                bomber = Assert.Single(state.Map.Entities.OfType<Aircraft>());
            }
        }

        Assert.Equal(2, headings.Count);
        Assert.True(Math.Abs(UnitTurning.GetSignedDifference(headings[0], headings[1])) > 64);
        Assert.Equal(6u, bomber.ShotSequence);
        Assert.Equal(home, bomber.Position);
        Assert.Equal(AircraftFlightState.Parked, bomber.FlightState);
        Assert.Equal(BomberSortie.ReloadDuration, bomber.Sortie!.ReloadTicks);
        Assert.False(state.IsCommandValid(attack));
        bomber.AssignDestination(target);
        for (int wait = 0; wait < BomberSortie.ReloadDuration; wait++)
        {
            state.ApplyTick(++tick, []);
            Assert.Equal(AircraftFlightState.Parked, bomber.FlightState);
        }
        Assert.True(state.IsCommandValid(attack));
        state.ApplyTick(++tick, []);
        Assert.Equal(AircraftFlightState.TakingOff, bomber.FlightState);
    }

    /// <summary>
    /// Drops a bomb from the aircraft's height and lets it fall onto its target.
    /// </summary>
    [Fact]
    public void ABombFallsFromTheAircraftHeight()
    {
        var map = CreateMap();
        Aircraft bomber = AddBomber(map, ownerId: 1, pixelX: 300, pixelY: 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 348, pixelY: 300);
        bomber.ApplyRotation(0x40);
        bomber.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        var combat = new CombatSystem(map);

        combat.AdvanceTick();

        Projectile bomb = Assert.Single(map.Entities.OfType<Projectile>());
        Assert.Equal(ProjectileKind.Bomb, WeaponCatalog.Get(bomb.WeaponId).Kind);
        Assert.Equal(AircraftFlightRules.CruiseHeightInPixels, bomb.LaunchHeightInPixels);
        Assert.Equal(0, bomb.ImpactHeightInPixels);
        Assert.Equal(0, bomb.ApexHeightInPixels);
        Assert.Equal(AircraftFlightRules.CruiseHeightInPixels, bomb.HeightInPixels);

        int previousHeight = bomb.HeightInPixels;
        while (map.Entities.Contains(bomb))
        {
            Assert.True(bomb.HeightInPixels <= previousHeight, "The bomb rose while falling.");
            previousHeight = bomb.HeightInPixels;
            combat.AdvanceTick();
        }

        Assert.True(victim.HitPoints < victim.MaximumHitPoints, "The bomb did no damage.");
    }

    /// <summary>The cursor filters mixed selections and excludes the Reaper from air attacks.</summary>
    [Fact]
    public void OnlyAntiAirWeaponsReceiveAnAirAttackOrder()
    {
        GameMap map = CreateMap();
        Aircraft target = AddFighter(map, ownerId: 2, pixelX: 400, pixelY: 320);
        var reaper = UnitFactory.Create(UnitDefinitionCatalog.Get(71),
            FixedVector2.FromPixels(300, 320), 1, Guid.NewGuid(), 0);
        Infantry rocketeer = AddUnit(map, 15, ownerId: 1, pixelX: 270, pixelY: 320);

        Assert.Null(UnitActionTargetResolver.Resolve([reaper], 1, target));
        Assert.Null(UnitActionTargetResolver.ResolveForcedAttack([reaper], 1, target));
        var order = Assert.IsType<UnitActionTarget>(UnitActionTargetResolver.Resolve([rocketeer, reaper], 1, target));
        Assert.Equal(rocketeer.Id, Assert.Single(order.ActorIds));
    }

    /// <summary>
    /// Lets anti-air fire reach a cruising aircraft that ground weapons cannot touch.
    /// </summary>
    /// <remarks>
    /// The blast of an area weapon only reaches what is at its own height. Without carrying
    /// the target's height into the shot, flak would burst at ground level and leave the
    /// aircraft it was aimed at completely unharmed.
    /// </remarks>
    [Fact]
    public void FlakReachesCruisingAircraftAndGroundFireDoesNot()
    {
        var map = CreateMap();
        AddTower(map, FlakTowerDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        Aircraft target = AddFighter(map, ownerId: 2, pixelX: 480, pixelY: 336);
        var combat = new CombatSystem(map);

        Assert.True(target.IsAirborne);
        for (int tick = 0; tick < 60 && target.HitPoints == target.MaximumHitPoints; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.True(target.HitPoints < target.MaximumHitPoints, "The flak tower never hit.");

        var groundMap = CreateMap();
        AddTower(groundMap, GuardCannonDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        Aircraft safe = AddFighter(groundMap, ownerId: 2, pixelX: 400, pixelY: 336);
        var groundCombat = new CombatSystem(groundMap);

        for (int tick = 0; tick < 60; tick++)
        {
            groundCombat.AdvanceTick();
        }

        Assert.Equal(safe.MaximumHitPoints, safe.HitPoints);
    }

    /// <summary>
    /// Shows a directed jet and burns the area in front of the flamethrower.
    /// </summary>
    [Fact]
    public void AFlamethrowerShowsAJetAndBurnsAnArea()
    {
        var map = CreateMap();
        Infantry burner = AddUnit(map, FlamethrowerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 340, pixelY: 300);
        burner.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);

        new CombatSystem(map).AdvanceTick();

        WeaponDefinition weapon = WeaponCatalog.Get(
            CombatDefinitionCatalog.Get(FlamethrowerDefinitionId).WeaponIds[0]);
        Assert.Equal(ProjectileKind.Flame, weapon.Kind);
        Assert.Equal(-1, weapon.ImpactSpriteId);

        VisualEffectEntity jet = Assert.Single(
            map.Entities.OfType<VisualEffectEntity>(),
            effect => effect.SpriteId == weapon.FlightSpriteId);
        Assert.Equal(weapon.FlightSpriteId, jet.SpriteId);
        Assert.True(victim.HitPoints < victim.MaximumHitPoints, "The flame did no damage.");
    }

    /// <summary>
    /// Creates, persists, advances, and removes the procedural effect of a wave weapon.
    /// </summary>
    [Fact]
    public void AWaveWeaponCreatesAPersistentExpandingWave()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 991);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        Infantry attacker = AddUnit(map, ScourgeDemonDefinitionId, 1, 300, 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, 2, 400, 300);
        victim.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, victim.Position);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        var combat = new CombatSystem(map);

        combat.AdvanceTick();

        // The Geissseldaemon carries two muzzles on its firing frame, so one trigger sends
        // out two rings.
        WaveEffectEntity[] waves = map.Entities
            .OfType<WaveEffectEntity>()
            .OrderBy(entity => entity.Id)
            .ToArray();
        Assert.Equal(2, waves.Length);
        WaveEffectEntity wave = waves[0];
        Assert.Equal(0, wave.ElapsedTicks);
        victim.CancelActionAndMovement();
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        WaveEffectEntity restoredWave = Assert.Single(
            restored.Map.Entities.OfType<WaveEffectEntity>(),
            entity => entity.Id == wave.Id);
        Assert.Equal(wave.MaximumRadiusInPixels, restoredWave.MaximumRadiusInPixels);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));

        for (int tick = 0; tick < wave.DurationTicks; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.DoesNotContain(wave, map.Entities);
    }

    /// <summary>
    /// Plays the suicide preparation before blowing up the carrier and its surroundings.
    /// </summary>
    [Fact]
    public void ASuicideChargeTakesItsCarrierWithIt()
    {
        var map = CreateMap();
        Infantry bomber = AddUnit(map, KamikazeDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 330, pixelY: 300);
        bomber.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);

        var combat = new CombatSystem(map);
        combat.AdvanceTick();

        Assert.False(bomber.IsDestroyed);
        Assert.True(bomber.IsPreparingSuicide);
        Assert.Equal(0x80, bomber.BodyAngle);
        Assert.Equal(0x168, bomber.RawAnimationSelector);

        for (int tick = 0; tick < 12; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.True(bomber.IsDestroyed, "The carrier survived its own charge.");

        // The charge kills its carrier rather than deleting it, so the carrier leaves the map
        // from the destruction system's removal pass at the start of the following tick.
        Assert.Contains(bomber, map.Entities);
        combat.AdvanceTick();

        Assert.DoesNotContain(bomber, map.Entities);
        Assert.True(victim.HitPoints < victim.MaximumHitPoints, "The charge did no damage.");
        Assert.Contains(
            map.Entities.OfType<VisualEffectEntity>(),
            effect => effect.SpriteId == 5 && effect.AnimationIndex == 10);
    }

    /// <summary>
    /// Lands a bolt without rolling for accuracy.
    /// </summary>
    [Fact]
    public void ABoltAlwaysLands()
    {
        WeaponDefinition bolt = WeaponCatalog.All.Single(
            weapon => weapon.Kind == ProjectileKind.Bolt);

        Assert.False(bolt.RollsForAccuracy);
        Assert.False(bolt.AlwaysDamagesArea);
        Assert.True(bolt.Flags.HasFlag(WeaponFlags.NoScatter));
    }

    /// <summary>
    /// Carries a standing bolt and a falling bomb through a snapshot round trip.
    /// </summary>
    /// <remarks>
    /// A bolt is not a sprite but a list of coordinates, so unlike every other effect it has
    /// to be written out in full or a recovering peer would draw nothing.
    /// </remarks>
    [Fact]
    public void BeamsAndBombsSurviveASnapshotRoundTrip()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 555);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        StructureEntity generator = AddTower(
            map, LightningGeneratorDefinitionId, ownerId: 1, tileX: 10, tileY: 10);
        AimWeaponMountAt(
            generator,
            AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 480, pixelY: 336));
        CombatTestTiming.FireNext(new CombatSystem(map), generator);
        Aircraft bomber = AddBomber(map, ownerId: 1, pixelX: 200, pixelY: 200);
        Infantry bombTarget = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 248, pixelY: 200);
        bomber.ApplyRotation(0x40);
        bomber.AssignAction(UnitActionKind.Attack, bombTarget.Id, bombTarget.Position);

        state.ApplyTick(1, []);

        BeamEffectEntity bolt = Assert.Single(state.Map.Entities.OfType<BeamEffectEntity>());
        Projectile bomb = Assert.Single(state.Map.Entities.OfType<Projectile>());

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        BeamEffectEntity restoredBolt = Assert.Single(
            restored.Map.Entities.OfType<BeamEffectEntity>());
        Assert.Equal(bolt.Style, restoredBolt.Style);
        Assert.Equal(bolt.DurationTicks, restoredBolt.DurationTicks);
        Assert.Equal(bolt.Nodes, restoredBolt.Nodes);

        Projectile restoredBomb = Assert.Single(restored.Map.Entities.OfType<Projectile>());
        Assert.Equal(bomb.LaunchPosition, restoredBomb.LaunchPosition);
        Assert.Equal(bomb.LaunchHeightInPixels, restoredBomb.LaunchHeightInPixels);
        Assert.Equal(bomb.HeightInPixels, restoredBomb.HeightInPixels);

        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Creates an empty open map with a fixed seed.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(31337);
        return map;
    }

    /// <summary>Adds one infantry unit at a pixel position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddUnit(GameMap map, int definitionId, int ownerId, int pixelX, int pixelY)
    {
        var unit = new Infantry(
            FixedVector2.FromPixels(pixelX, pixelY),
            maximumHitPoints: 450,
            ownerId,
            definitionId,
            spriteId: 212);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adds one cruising bomber at a pixel position.</summary>
    /// <param name="map">The map receiving the aircraft.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added aircraft.</returns>
    private static Aircraft AddBomber(GameMap map, int ownerId, int pixelX, int pixelY) =>
        AddAircraft(map, definitionId: 127, spriteId: 178, ownerId, pixelX, pixelY);

    /// <summary>Adds one cruising fighter at a pixel position.</summary>
    /// <param name="map">The map receiving the aircraft.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added aircraft.</returns>
    private static Aircraft AddFighter(GameMap map, int ownerId, int pixelX, int pixelY) =>
        AddAircraft(map, FighterDefinitionId, spriteId: 180, ownerId, pixelX, pixelY);

    /// <summary>Adds one cruising aircraft at a pixel position.</summary>
    /// <param name="map">The map receiving the aircraft.</param>
    /// <param name="definitionId">The aircraft definition.</param>
    /// <param name="spriteId">The aircraft sprite.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added aircraft.</returns>
    private static Aircraft AddAircraft(
        GameMap map,
        int definitionId,
        int spriteId,
        int ownerId,
        int pixelX,
        int pixelY)
    {
        var aircraft = new Aircraft(
            FixedVector2.FromPixels(pixelX, pixelY),
            maximumHitPoints: 1500,
            ownerId,
            definitionId,
            spriteId)
        {
            Height = AircraftFlightRules.CruiseHeight,
        };
        aircraft.EnterFlightState(AircraftFlightState.Flying);
        map.AddEntity(aircraft);
        return aircraft;
    }

    /// <summary>
    /// Points a weapon mount at its target so its owner can fire in the next tick.
    /// </summary>
    /// <param name="attacker">The entity carrying the mount.</param>
    /// <param name="target">The entity to aim at.</param>
    /// <remarks>
    /// A mount has to finish turning before the shot goes off. Tests that are about the shot
    /// rather than about the turning start from an aligned mount.
    /// </remarks>
    private static void AimWeaponMountAt(GameEntity attacker, GameEntity target)
    {
        SecondarySpriteState mount = attacker.SecondarySprite
            ?? throw new InvalidOperationException("The attacker carries no weapon mount.");
        mount.Angle = KkndDirectionAngle.FromVector(
            (target.Position.X - attacker.Position.X).RawValue,
            (target.Position.Y - attacker.Position.Y).RawValue,
            fallback: 0);
        mount.Direction = KkndDirectionAngle.ToSixteenDirection(mount.Angle);
    }

    /// <summary>Adds one operational tower at a tile position.</summary>
    /// <param name="map">The map receiving the tower.</param>
    /// <param name="definitionId">The tower definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added tower.</returns>
    private static StructureEntity AddTower(
        GameMap map,
        int definitionId,
        int ownerId,
        int tileX,
        int tileY)
    {
        StructureEntity tower = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            FixedVector2.FromPixels(
                (tileX * MapTile.WidthInPixels) + (MapTile.WidthInPixels / 2),
                (tileY * MapTile.HeightInPixels) + (MapTile.HeightInPixels / 2)),
            ownerId);
        tower.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(tower);
        return tower;
    }
}
