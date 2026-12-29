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
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the firing cycle, the flight of shots, and the damage they deal.
/// </summary>
public sealed class CombatSystemTests
{
    /// <summary>The Remnants machine gunner: hit scan, three shots per volley.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants dirt bike, used as a second armed unit.</summary>
    private const int DirtBikeDefinitionId = 51;

    /// <summary>The Remnants hover buggy, used as a vehicle with a rotating turret.</summary>
    private const int HoverBuggyDefinitionId = 52;

    /// <summary>The Remnants guard cannon, a direct-fire tower.</summary>
    private const int GuardCannonDefinitionId = 103;

    /// <summary>The Remnants Behemoth, which fires two attack channels together.</summary>
    private const int BehemothDefinitionId = 57;

    /// <summary>The special Colossus unit, whose bolt redirects to intervening fences.</summary>
    private const int ColossusDefinitionId = 148;

    /// <summary>The Mechanoids Plasma Fortress, whose dome carries two barrels.</summary>
    private const int PlasmaFortressDefinitionId = 69;

    /// <summary>The small Remnants prototype chassis.</summary>
    private const int SmallRemnantsChassisDefinitionId = 133;

    /// <summary>The module-table index of the Remnants plasma assembly.</summary>
    private const int PlasmaWeaponIndex = 18;

    /// <summary>The module-table index of the Remnants transport assembly.</summary>
    private const int TransportWeaponIndex = 0;

    /// <summary>
    /// Fires at an ordered target and takes hit points off it.
    /// </summary>
    [Fact]
    public void AnOrderedUnitFiresAtItsTarget()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        Order(attacker, victim);

        new CombatSystem(map).AdvanceTick();

        // Accuracy is deterministic per entity, so the machine gunner either hits or misses
        // reproducibly; the first muzzle fires immediately, but the animation is not done.
        Assert.Equal(1u, attacker.ShotSequence);
        Assert.Equal(0, attacker.VolleyShotIndex);
        Assert.True(attacker.IsFiring);
        Assert.Equal(0, attacker.AttackCooldownTicks);
        Assert.Empty(map.Entities.OfType<Projectile>());
        Assert.NotEmpty(map.Entities.OfType<VisualEffectEntity>());
    }

    /// <summary>
    /// Fires a burst at the short fire delay and then waits out the long reload.
    /// </summary>
    [Fact]
    public void AVolleyIsFollowedByTheReload()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        Order(attacker, victim);
        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        var combat = new CombatSystem(map);

        var shotTicks = new List<int>();
        for (int tick = 0; tick < 80; tick++)
        {
            uint before = attacker.ShotSequence;
            combat.AdvanceTick();
            if (attacker.ShotSequence != before)
            {
                shotTicks.Add(tick);
            }
        }

        Assert.Equal(3, definition.ShotsPerVolley);
        Assert.True(shotTicks.Count >= 4, $"Expected several shots but got {shotTicks.Count}.");

        // Four animation steps, then one fire step; the final reload is 51 steps. Absolute shot steps 1, 6, 11, 66 map
        // to simulation ticks 1, 4, 8, 44.
        Assert.Equal(3, shotTicks[1] - shotTicks[0]);
        Assert.Equal(4, shotTicks[2] - shotTicks[1]);
        Assert.Equal(36, shotTicks[3] - shotTicks[2]);
    }

    /// <summary>
    /// Sends a flying shot on its way instead of resolving it at once.
    /// </summary>
    [Fact]
    public void ADirectWeaponCreatesAProjectileThatTravels()
    {
        var map = CreateMap();
        Tower tower = AddTower(map, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 11, tileY: 5);
        AimWeaponMountAt(tower, victim);
        var combat = new CombatSystem(map);

        CombatTestTiming.FireNext(combat, tower);

        Projectile projectile = Assert.Single(map.Entities.OfType<Projectile>());
        Assert.Equal(tower.Id, projectile.ShooterId);
        Assert.Equal(victim.Id, projectile.TargetEntityId);
        Assert.Equal(ProjectileKind.Direct, WeaponCatalog.Get(projectile.WeaponId).Kind);

        // The shot leaves the barrel of the frame the turret is showing, not the middle of
        // the building.
        MuzzleOffset muzzle = Assert.Single(MuzzleCatalog.GetMuzzles(
            tower.DefinitionId,
            channelIndex: 0,
            KkndDirectionAngle.FromVector(
                (victim.Position.X - tower.Position.X).RawValue,
                (victim.Position.Y - tower.Position.Y).RawValue,
                fallback: 0),
            groupIndex: 0));
        Assert.Equal(
            tower.Position.X + Fixed64.FromInt32(muzzle.XInPixels),
            projectile.Position.X);
        Assert.Equal(
            tower.Position.Y + Fixed64.FromInt32(muzzle.YInPixels),
            projectile.Position.Y);
        FixedVector2 launchPosition = projectile.Position;

        combat.AdvanceTick();

        Assert.NotEqual(launchPosition, projectile.Position);
        Assert.Equal(1, projectile.ElapsedTicks);
    }

    /// <summary>
    /// Lands a flying shot on its target and leaves an impact effect behind.
    /// </summary>
    [Fact]
    public void AProjectileImpactsAndDealsDamage()
    {
        var map = CreateMap();
        Tower tower = AddTower(map, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 11, tileY: 5);
        var combat = new CombatSystem(map);

        for (int tick = 0; tick < 60 && map.Entities.Contains(victim); tick++)
        {
            combat.AdvanceTick();
        }

        Assert.True(
            victim.HitPoints < victim.MaximumHitPoints || victim.IsDestroyed,
            "The guard cannon never damaged its target.");
        Assert.NotEmpty(map.Entities.OfType<VisualEffectEntity>());
    }

    /// <summary>
    /// Deals the damage of the match balance, so a weapon without damage against infantry hurts nobody.
    /// </summary>
    [Fact]
    public void AShotDealsTheDamageOfTheMatchBalance()
    {
        var map = CreateMap();
        Tower tower = AddTower(map, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 11, tileY: 5);
        int weaponId = CombatDefinitionCatalog.Get(tower.DefinitionId).WeaponIds[0];
        map.AssignCombatBalance(CombatBalance.Default.WithBaseDamage(weaponId, DamageClass.Infantry, 0));
        var combat = new CombatSystem(map);

        for (int tick = 0; tick < 60; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.NotEmpty(map.Entities.OfType<VisualEffectEntity>());
        Assert.Equal(victim.MaximumHitPoints, victim.HitPoints);
    }

    /// <summary>
    /// Puts one shot into the air per barrel instead of one shot per trigger.
    /// </summary>
    [Fact]
    public void ATwinBarrelledUnitFiresOneShotFromEachBarrel()
    {
        var map = CreateMap();
        Vehicle attacker = AddVehicle(map, PlasmaFortressDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        attacker.SecondarySprite = new SecondarySpriteState(164);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 11, tileY: 5);
        Order(attacker, victim);

        // The dome has to finish turning towards its target before the first shot goes off.
        var combat = new CombatSystem(map);
        for (int tick = 0; tick < 16 && attacker.ShotSequence == 0; tick++)
        {
            combat.AdvanceTick();
        }

        Projectile[] shots = map.Entities
            .OfType<Projectile>()
            .OrderBy(projectile => projectile.Id)
            .ToArray();
        Assert.Equal(2, shots.Length);
        Assert.All(shots, shot => Assert.Equal(43, shot.WeaponId));
        Assert.All(shots, shot => Assert.Equal(attacker.Id, shot.ShooterId));

        // The two shots leave from different barrels, and neither one from the hull centre.
        Assert.NotEqual(shots[0].LaunchPosition, shots[1].LaunchPosition);
        Assert.All(shots, shot => Assert.NotEqual(attacker.Position, shot.LaunchPosition));

        // The two barrels do not start the reload; completing the animation does.
        Assert.Equal(0, attacker.AttackCooldownTicks);
        CombatTestTiming.FinishAnimation(combat, attacker);
        Assert.Equal(1, CombatDefinitionCatalog.Get(PlasmaFortressDefinitionId).ShotsPerVolley);
        Assert.Equal(0, attacker.VolleyShotIndex);
        Assert.Equal(2u, attacker.ShotSequence);
        Assert.True(attacker.AttackCooldownTicks > 0);
    }

    /// <summary>
    /// Fires both channels at their own frames within a shared animation.
    /// </summary>
    [Fact]
    public void AUnitFiresItsChannelsAtTheirAnimationFrames()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 20260822);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        Vehicle attacker = AddVehicle(map, BehemothDefinitionId, 1, 5, 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, 2, 10, 5);
        victim.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, victim.Position);
        Order(attacker, victim);

        var combat = new CombatSystem(map);
        CombatTestTiming.FireNext(combat, attacker);

        // Frames 0, 2 and 4 fire the gun; frame 7 fires the pair of rockets.
        Assert.Equal(1u, attacker.ShotSequence);
        Assert.DoesNotContain(map.Entities.OfType<Projectile>(), projectile => projectile.WeaponId == 31);
        CombatTestTiming.FireNext(combat, attacker);
        Assert.Equal(2u, attacker.ShotSequence);
        CombatTestTiming.FireNext(combat, attacker);
        Assert.Equal(3u, attacker.ShotSequence);
        CombatTestTiming.FireNext(combat, attacker);
        Assert.Equal(5u, attacker.ShotSequence);
        Assert.Equal(0, attacker.VolleyShotIndex);
        Assert.Equal(0, attacker.SecondaryVolleyShotIndex);
        Assert.Equal(0, attacker.SecondaryAttackCooldownTicks);
        Assert.Contains(map.Entities.OfType<Projectile>(), projectile => projectile.WeaponId == 31);
        victim.CancelActionAndMovement();
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Vehicle restoredAttacker = Assert.Single(
            restored.Map.Entities.OfType<Vehicle>(),
            vehicle => vehicle.Id == attacker.Id);
        Assert.Equal(
            attacker.SecondaryAttackCooldownTicks,
            restoredAttacker.SecondaryAttackCooldownTicks);
        Assert.Equal(attacker.SecondaryVolleyShotIndex, restoredAttacker.SecondaryVolleyShotIndex);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Redirects a marked weapon to the first fence in its line instead of shooting through it.
    /// </summary>
    [Fact]
    public void ARedirectingWeaponHitsTheBlockingFence()
    {
        var map = CreateMap();
        Vehicle attacker = AddVehicle(map, ColossusDefinitionId, 1, 5, 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, 2, 10, 5);
        victim.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, victim.Position);
        var fence = new Fence(
            TilePosition(7, 5),
            maximumHitPoints: 600,
            ownerId: 2,
            definitionId: 115,
            spriteId: 249,
            FenceKind.Barricade);
        fence.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(fence);
        Order(attacker, victim);

        var combat = new CombatSystem(map);
        for (int tick = 0; tick < 20 && attacker.ShotSequence == 0; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.True(fence.HitPoints < fence.MaximumHitPoints);
        Assert.Equal(victim.MaximumHitPoints, victim.HitPoints);
        Assert.Equal(1u, attacker.ShotSequence);
    }

    /// <summary>
    /// Removes a unit from the map once its hit points run out.
    /// </summary>
    [Fact]
    public void ADestroyedUnitLeavesTheMap()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 7, tileY: 5);
        victim.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, victim.Position);
        Order(attacker, victim);
        var combat = new CombatSystem(map);

        for (int tick = 0; tick < 4000 && map.Entities.Contains(victim); tick++)
        {
            combat.AdvanceTick();
        }

        // A lethal hit must release the order before a snapshot can see a dangling reference.
        Assert.True(victim.IsDestroyed);
        Assert.DoesNotContain(victim, map.Entities);
        Assert.Null(attacker.PendingActionKind);
        Assert.Null(attacker.TargetEntityId);

        uint finalShot = attacker.ShotSequence;
        combat.AdvanceTick();
        Assert.Equal(finalShot, attacker.ShotSequence);
    }

    /// <summary>
    /// Lets a defensive tower pick its own target without an order.
    /// </summary>
    [Fact]
    public void ATowerAcquiresATargetOnItsOwn()
    {
        var map = CreateMap();
        Tower tower = AddTower(map, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 10, tileY: 5);

        Assert.Null(tower.TargetEntityId);

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(victim.Id, tower.TargetEntityId);
    }

    /// <summary>
    /// Lets an idle armed unit defend itself without receiving an attack order.
    /// </summary>
    [Fact]
    public void AnIdleUnitAcquiresATargetOnItsOwn()
    {
        var map = CreateMap();
        Infantry defender = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);

        Assert.Null(defender.PendingActionKind);

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(1u, defender.ShotSequence);
        Assert.Null(defender.PendingActionKind);
        Assert.Equal(defender.Position, defender.Destination);
    }

    /// <summary>
    /// Lets an idle armed vehicle defend itself without receiving an attack order.
    /// </summary>
    [Fact]
    public void AnIdleVehicleAcquiresATargetOnItsOwn()
    {
        var map = CreateMap();
        Vehicle defender = AddVehicle(map, DirtBikeDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(1u, defender.ShotSequence);
        Assert.Null(defender.PendingActionKind);
        Assert.Equal(defender.Position, defender.Destination);
    }

    /// <summary>
    /// Turns an idle vehicle turret back towards the vehicle's movement direction.
    /// </summary>
    [Fact]
    public void VehicleTurretFollowsBodyWithoutShotDirection()
    {
        var map = CreateMap();
        Vehicle vehicle = AddVehicle(map, HoverBuggyDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        vehicle.ApplyRotation(0x40);
        vehicle.SecondarySprite = new SecondarySpriteState(spriteId: 239)
        {
            Angle = 0x00,
        };

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(TurretController.RotationStepPerTick, vehicle.SecondarySprite.Angle);
    }

    /// <summary>
    /// Keeps the turret on its shot direction during cooldown instead of following the body.
    /// </summary>
    [Fact]
    public void ShotDirectionHasPriorityDuringWeaponCooldown()
    {
        var map = CreateMap();
        Vehicle attacker = AddVehicle(
            map,
            HoverBuggyDefinitionId,
            ownerId: 1,
            tileX: 5,
            tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        attacker.ApplyRotation(0xC0);
        attacker.SecondarySprite = new SecondarySpriteState(spriteId: 239)
        {
            Angle = 0x00,
        };
        attacker.AttackCooldownTicks = 5;
        Order(attacker, victim);
        var combat = new CombatSystem(map);

        for (int tick = 0; tick < 4; tick++)
        {
            combat.AdvanceTick();
        }

        // Four steps towards the shot direction 0x40, not towards the body angle 0xC0, which
        // the mount would approach the other way round.
        Assert.Equal(4 * TurretController.RotationStepPerTick, attacker.SecondarySprite.Angle);
        Assert.Equal(0u, attacker.ShotSequence);
        Assert.Equal(1, attacker.AttackCooldownTicks);
    }

    /// <summary>
    /// Prevents automatic attacks on regular buildings and clears an ineligible retained tower target.
    /// </summary>
    [Fact]
    public void RegularBuildingsRequireAnExplicitAttackOrder()
    {
        var map = CreateMap();
        Tower tower = AddTower(map, ownerId: 1, tileX: 5, tileY: 5);
        Building enemyBuilding = AddBuilding(map, ownerId: 2, tileX: 7, tileY: 5);
        tower.TargetEntityId = enemyBuilding.Id;

        new CombatSystem(map).AdvanceTick();

        Assert.Null(tower.TargetEntityId);
        Assert.Equal(0u, tower.ShotSequence);
        Assert.Equal(enemyBuilding.MaximumHitPoints, enemyBuilding.HitPoints);
    }

    /// <summary>Prefers mobile units over defensive towers.</summary>
    [Fact]
    public void TargetSelectionPrefersMobileUnitsOverTowers()
    {
        var map = CreateMap();
        Tower tower = AddTower(map, ownerId: 1, tileX: 5, tileY: 5);
        StructureEntity enemyTower = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(GuardCannonDefinitionId),
            TilePosition(6, 5),
            ownerId: 2);
        enemyTower.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(enemyTower);
        Infantry distantUnit = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 10, tileY: 5);

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(distantUnit.Id, tower.TargetEntityId);
    }

    /// <summary>
    /// Ignores a target that is out of range instead of firing at it.
    /// </summary>
    [Fact]
    public void AnOutOfRangeTargetIsNotFiredAt()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 2, tileY: 2);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 25, tileY: 2);
        Order(attacker, victim);

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(0u, attacker.ShotSequence);
        Assert.Equal(victim.MaximumHitPoints, victim.HitPoints);
    }

    /// <summary>
    /// Does not shoot at friendly units, only at other players.
    /// </summary>
    [Fact]
    public void FriendlyUnitsAreNotAcquired()
    {
        var map = CreateMap();
        Tower tower = AddTower(map, ownerId: 1, tileX: 5, tileY: 5);
        AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 8, tileY: 5);

        new CombatSystem(map).AdvanceTick();

        Assert.Null(tower.TargetEntityId);
        Assert.Equal(0u, tower.ShotSequence);
    }

    /// <summary>
    /// Blocks a shot whose line of sight crosses impassable terrain.
    /// </summary>
    [Fact]
    public void ImpassableTerrainBlocksTheShot()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, DirtBikeDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        Order(attacker, victim);
        for (int column = 6; column <= 7; column++)
        {
            map.Tiles[column, 5].Terrain = TerrainAttribute.Impassable;
        }

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(0u, attacker.ShotSequence);
        Assert.Equal(victim.MaximumHitPoints, victim.HitPoints);
    }

    /// <summary>
    /// Keeps combat reproducible across a snapshot round trip.
    /// </summary>
    [Fact]
    public void CombatSurvivesASnapshotRoundTrip()
    {
        LockstepGameState first = CreateMatch();
        LockstepGameState second = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(first));

        for (int tick = 1; tick <= 30; tick++)
        {
            first.ApplyTick(tick, []);
            second.ApplyTick(tick, []);
        }

        Assert.Equal(GameStateHasher.Compute(first), GameStateHasher.Compute(second));

        // The hash only proves agreement; check that a battle actually happened.
        DamageableEntity attacker = first.Map.Entities
            .OfType<DamageableEntity>()
            .First(entity => entity.OwnerId == 1);
        Assert.True(attacker.ShotSequence > 0, "No shot was fired during the round trip.");
    }

    /// <summary>
    /// Produces the same battle regardless of the order the entities are stored in.
    /// </summary>
    /// <remarks>
    /// Every random stream belongs to one entity, so nothing about the outcome may depend on
    /// how the entity list happens to be sorted.
    /// </remarks>
    [Fact]
    public void CombatDoesNotDependOnEntityOrder()
    {
        int[] forward = RunBattle(reversed: false);
        int[] backward = RunBattle(reversed: true);

        Assert.Equal(forward, backward);
    }

    /// <summary>
    /// Runs a fixed skirmish and reports the hit points left on both sides.
    /// </summary>
    /// <param name="reversed">Whether the entities are added in reverse order.</param>
    /// <returns>The remaining hit points of attacker and victim.</returns>
    private static int[] RunBattle(bool reversed)
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260822);
        var attackerId = new Guid("11111111-1111-1111-1111-111111111111");
        var victimId = new Guid("22222222-2222-2222-2222-222222222222");

        Infantry attacker = CreateUnit(GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5, id: attackerId);
        Infantry victim = CreateUnit(GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5, id: victimId);
        foreach (Infantry unit in reversed ? [victim, attacker] : new[] { attacker, victim })
        {
            map.AddEntity(unit);
        }

        Order(attacker, victim);
        var combat = new CombatSystem(map);
        for (int tick = 0; tick < 200; tick++)
        {
            combat.AdvanceTick();
        }

        return [attacker.HitPoints, victim.HitPoints];
    }

    /// <summary>
    /// Creates a two-player match with one attacker and one victim in range.
    /// </summary>
    /// <returns>The prepared game state.</returns>
    private static LockstepGameState CreateMatch()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 4242);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        Order(attacker, victim);
        return state;
    }

    /// <summary>
    /// Fires the weapon a modular vehicle was assembled with instead of nothing at all.
    /// </summary>
    [Fact]
    public void AnAssembledPrototypeFiresItsAssemblyWeapon()
    {
        var map = CreateMap();
        MobileEntity attacker = AddPrototype(map, PlasmaWeaponIndex, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        Order(attacker, victim);
        AimWeaponMountAt(attacker, victim);

        CombatTestTiming.FireNext(new CombatSystem(map), attacker);

        Assert.Equal(1u, attacker.ShotSequence);
        Assert.True(attacker.IsFiring);
        Assert.Equal(0, attacker.AttackCooldownTicks);
        Projectile shot = Assert.Single(map.Entities.OfType<Projectile>());

        // The muzzle sits on the upper assembly, so the shot does not start in the middle
        // of the vehicle the way it did before the assembly muzzles were recovered.
        Assert.NotEqual(attacker.Position, shot.LaunchPosition);
    }

    /// <summary>
    /// Leaves a modular vehicle whose assembly carries no weapon unable to fire.
    /// </summary>
    [Fact]
    public void AnAssembledPrototypeWithoutAWeaponHoldsItsFire()
    {
        var map = CreateMap();
        MobileEntity attacker = AddPrototype(map, TransportWeaponIndex, tileX: 5, tileY: 5);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        Order(attacker, victim);
        AimWeaponMountAt(attacker, victim);

        new CombatSystem(map).AdvanceTick();

        Assert.Equal(0u, attacker.ShotSequence);
        Assert.Empty(map.Entities.OfType<Projectile>());
    }

    /// <summary>Adds one assembled modular vehicle at a tile position.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="weaponIndex">The module-table index of the upper assembly.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added modular vehicle.</returns>
    private static MobileEntity AddPrototype(GameMap map, int weaponIndex, int tileX, int tileY)
    {
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex);
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(SmallRemnantsChassisDefinitionId),
            TilePosition(tileX, tileY),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0,
            configuration.ToConfigurationWord());
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Creates an empty open map large enough for the range tests.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260822);
        return map;
    }

    /// <summary>Orders one unit to attack another entity.</summary>
    /// <param name="attacker">The attacking unit.</param>
    /// <param name="target">The entity to attack.</param>
    private static void Order(MobileEntity attacker, GameEntity target) =>
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);

    /// <summary>Adds one infantry unit at a tile position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddUnit(GameMap map, int definitionId, int ownerId, int tileX, int tileY)
    {
        Infantry unit = CreateUnit(definitionId, ownerId, tileX, tileY, Guid.NewGuid());
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Creates one infantry unit with a fixed identifier.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="id">The deterministic entity identifier.</param>
    /// <returns>The created unit.</returns>
    private static Infantry CreateUnit(int definitionId, int ownerId, int tileX, int tileY, Guid id)
    {
        var unit = new Infantry(
            TilePosition(tileX, tileY),
            maximumHitPoints: 450,
            ownerId,
            definitionId,
            spriteId: 212);
        unit.RestorePersistentState(id);
        return unit;
    }

    /// <summary>Adds one vehicle at a tile position.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added vehicle.</returns>
    private static Vehicle AddVehicle(
        GameMap map,
        int definitionId,
        int ownerId,
        int tileX,
        int tileY)
    {
        var vehicle = new Vehicle(
            TilePosition(tileX, tileY),
            maximumHitPoints: 1200,
            ownerId,
            definitionId,
            spriteId: 230);
        map.AddEntity(vehicle);
        return vehicle;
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

    /// <summary>Adds one operational guard cannon at a tile position.</summary>
    /// <param name="map">The map receiving the tower.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added tower.</returns>
    private static Tower AddTower(GameMap map, int ownerId, int tileX, int tileY)
    {
        var tower = (Tower)StructureFactory.Create(
            BuildingDefinitionCatalog.Get(GuardCannonDefinitionId),
            TilePosition(tileX, tileY),
            ownerId);
        tower.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(tower);
        return tower;
    }

    /// <summary>Adds one operational regular building at a tile position.</summary>
    /// <param name="map">The map receiving the building.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added building.</returns>
    private static Building AddBuilding(GameMap map, int ownerId, int tileX, int tileY)
    {
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(75),
            TilePosition(tileX, tileY),
            ownerId));
        building.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(building);
        return building;
    }

    /// <summary>Converts tile coordinates into a centred world position.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The world position at the tile centre.</returns>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            (tileX * MapTile.WidthInPixels) + (MapTile.WidthInPixels / 2),
            (tileY * MapTile.HeightInPixels) + (MapTile.HeightInPixels / 2));
}
