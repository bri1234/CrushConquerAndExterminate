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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies promotion, regeneration, wreckage, crushing, and the score table.
/// </summary>
public sealed class VeterancyAndWreckageTests
{
    /// <summary>The Remnants machine gunner.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants dirt bike, a fast light vehicle.</summary>
    private const int DirtBikeDefinitionId = 51;

    /// <summary>The Remnants small prototype chassis.</summary>
    private const int SmallChassisDefinitionId = 133;

    /// <summary>The Remnants fighter, used as an airborne victim.</summary>
    private const int FighterDefinitionId = 124;

    /// <summary>The special guard droid, used for a reliable travelling lethal shot.</summary>
    private const int GuardDroidDefinitionId = 150;

    /// <summary>
    /// Promotes an attacker once it has dealt its own maximum hit points in damage.
    /// </summary>
    [Fact]
    public void DamageDealtEarnsRanks()
    {
        var attacker = CreateUnit(GunnerDefinitionId, ownerId: 1, pixelX: 100, pixelY: 100);
        var victim = CreateUnit(GunnerDefinitionId, ownerId: 2, pixelX: 140, pixelY: 100);

        Assert.Equal(0, attacker.VeteranRank);

        Veterancy.CreditDamage(attacker, victim, attacker.MaximumHitPoints - 1);
        Assert.Equal(0, attacker.VeteranRank);

        Veterancy.CreditDamage(attacker, victim, 1);
        Assert.Equal(1, attacker.VeteranRank);

        Veterancy.CreditDamage(attacker, victim, attacker.MaximumHitPoints);
        Assert.Equal(2, attacker.VeteranRank);

        // The highest rank stops the count, so experience no longer grows.
        int experience = attacker.Experience;
        Veterancy.CreditDamage(attacker, victim, 500);
        Assert.Equal(experience, attacker.Experience);
    }

    /// <summary>
    /// Earns nothing for shooting one's own side.
    /// </summary>
    [Fact]
    public void FriendlyFireEarnsNoExperience()
    {
        var attacker = CreateUnit(GunnerDefinitionId, ownerId: 1, pixelX: 100, pixelY: 100);
        var friend = CreateUnit(GunnerDefinitionId, ownerId: 1, pixelX: 140, pixelY: 100);

        Veterancy.CreditDamage(attacker, friend, 1000);

        Assert.Equal(0, attacker.Experience);
        Assert.Equal(0, attacker.VeteranRank);
    }

    /// <summary>
    /// Fires faster and hits harder after a promotion.
    /// </summary>
    /// <remarks>
    /// The two effects compound: a veteran gets more shots off in the same time and each of
    /// them takes more off the target. Both ranks fire the same shots, so they roll the same
    /// numbers; several attackers make sure that some of those rolls hit.
    /// </remarks>
    [Fact]
    public void RanksShortenTheReloadAndRaiseTheDamage()
    {
        int rookieDamage = 0;
        int veteranDamage = 0;
        int rookieReload = 0;
        int veteranReload = 0;
        for (int attacker = 1; attacker <= 8; attacker++)
        {
            var attackerId = new Guid(attacker, 0x1111, 0x1111, 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x11);
            rookieDamage += FireOneVolley(attackerId, veteranRank: 0, out rookieReload);
            veteranDamage += FireOneVolley(attackerId, veteranRank: 2, out veteranReload);
        }

        Assert.True(
            veteranReload < rookieReload,
            $"A veteran reloaded in {veteranReload} ticks, a rookie in {rookieReload}.");
        Assert.True(
            veteranDamage > rookieDamage,
            $"A veteran dealt {veteranDamage} damage, a rookie {rookieDamage}.");
    }

    /// <summary>
    /// Fires one complete volley at a stationary target and reports what it cost the target.
    /// </summary>
    /// <param name="attackerId">The identifier that seeds the attacker's shots.</param>
    /// <param name="veteranRank">The rank the attacker fires at.</param>
    /// <param name="reloadTicks">Receives the reload the attacker waits afterwards.</param>
    /// <returns>The hit points the volley removed.</returns>
    private static int FireOneVolley(Guid attackerId, int veteranRank, out int reloadTicks)
    {
        var map = CreateMap();
        Infantry attacker = CreateUnit(GunnerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        attacker.RestorePersistentState(attackerId);
        map.AddEntity(attacker);
        Infantry victim = CreateUnit(GunnerDefinitionId, ownerId: 2, pixelX: 340, pixelY: 300);
        victim.RestorePersistentState(new Guid("22222222-2222-2222-2222-222222222222"));
        map.AddEntity(victim);
        victim.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, victim.Position);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        attacker.RestoreCombatState(0, 0, 0, veteranRank: veteranRank);
        CombatDefinition definition = CombatDefinitionCatalog.Get(GunnerDefinitionId);
        var combat = new CombatSystem(map);

        while (attacker.ShotSequence < (uint)definition.ShotsPerVolley)
        {
            combat.AdvanceTick();
        }

        CombatTestTiming.FinishAnimation(combat, attacker);
        reloadTicks = attacker.AttackCooldownTicks;
        return victim.MaximumHitPoints - victim.HitPoints;
    }

    /// <summary>
    /// Heals veteran infantry that stands still and nothing else.
    /// </summary>
    [Fact]
    public void VeteranInfantryHealsWhileIdle()
    {
        var map = CreateMap();
        Infantry veteran = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        veteran.ApplyDamage(200);
        veteran.RestoreCombatState(0, 0, 0, veteranRank: 1);

        Infantry rookie = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 340, pixelY: 300);
        rookie.ApplyDamage(200);

        int wounded = veteran.HitPoints;
        for (int tick = 0; tick < 400; tick++)
        {
            Veterancy.Regenerate(veteran);
            Veterancy.Regenerate(rookie);
        }

        Assert.True(veteran.HitPoints > wounded, "The veteran did not regenerate.");
        Assert.Equal(rookie.MaximumHitPoints - 200, rookie.HitPoints);
    }

    /// <summary>
    /// Blows up an aircraft shot down in flight, hurting whatever is underneath.
    /// </summary>
    /// <remarks>
    /// The crash is the heaviest blast in the game against infantry, so intercepting a bomber
    /// over one's own troops costs more than letting it pass.
    /// </remarks>
    [Fact]
    public void AnAircraftShotDownInFlightExplodesOnImpact()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 313);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        var damage = new DamageResolver(map);
        Aircraft doomed = AddFighter(map, ownerId: 2, pixelX: 300, pixelY: 300);
        Infantry below = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 320, pixelY: 300);

        damage.Apply(doomed, doomed.HitPoints);
        Assert.True(doomed.IsDestroyed);

        DamageResolver.DestroyedEntity wreck = Assert.Single(damage.TakeDestroyed());
        Assert.True(wreck.WasAirborne);

        var wreckage = new WreckageSystem(map, damage);

        // The blast belongs to the tick the wreck lands in, so nothing has gone off yet.
        Assert.False(
            wreckage.Detonate(wreck.Entity, wreck.WasAirborne),
            "A wreck still in the air reported a blast.");
        FallingAircraftWreckEntity falling = Assert.Single(
            map.Entities.OfType<FallingAircraftWreckEntity>());
        Assert.False(below.IsDestroyed, "The aircraft exploded before reaching the ground.");
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        FallingAircraftWreckEntity restoredFalling = Assert.Single(
            restored.Map.Entities.OfType<FallingAircraftWreckEntity>());
        Assert.Equal(falling.HeightInPixels, restoredFalling.HeightInPixels);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));

        while (map.Entities.Contains(falling))
        {
            wreckage.AdvanceTick(new CombatTickIndex(map));
        }

        Assert.True(below.IsDestroyed, "The crash left the infantry below unharmed.");
    }

    /// <summary>Preserves the special crash behavior of an Orion X across a save and reload.</summary>
    [Fact]
    public void OrionXWreckSurvivesSnapshotRoundTrip()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 313);
        state.AttachGameplayMap(CreateMap());
        state.Map.AddEntity(new FallingAircraftWreckEntity(
            FixedVector2.FromPixels(300, 300), 1, 266, Guid.NewGuid(), 147, 0, 48, isOrionX: true));

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        FallingAircraftWreckEntity wreck = Assert.Single(restored.Map.Entities.OfType<FallingAircraftWreckEntity>());

        Assert.True(wreck.IsOrionX);
        Assert.Equal(147, wreck.DefinitionId);
    }

    /// <summary>
    /// Sets off the demolition charge a modular vehicle was built with.
    /// </summary>
    [Fact]
    public void ADemolitionChargeGoesOffWithItsVehicle()
    {
        var map = CreateMap();
        var damage = new DamageResolver(map);
        Vehicle carrier = AddChassis(
            map,
            ownerId: 2,
            pixelX: 300,
            pixelY: 300,
            withDemolitionCharge: true);
        Infantry bystander = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 320, pixelY: 300);

        damage.Apply(carrier, carrier.HitPoints);

        Assert.True(new WreckageSystem(map, damage).Detonate(carrier, wasAirborne: false));
        Assert.True(bystander.IsDestroyed, "The charge left the bystander unharmed.");

        // A vehicle without the module leaves nothing behind.
        var quietMap = CreateMap();
        var quietDamage = new DamageResolver(quietMap);
        Vehicle plain = AddChassis(
            quietMap,
            ownerId: 2,
            pixelX: 300,
            pixelY: 300,
            withDemolitionCharge: false);
        quietDamage.Apply(plain, plain.HitPoints);

        Assert.False(new WreckageSystem(quietMap, quietDamage).Detonate(plain, wasAirborne: false));
    }

    /// <summary>
    /// Resolves infantry standing where a moving enemy vehicle is by evasion or crushing.
    /// </summary>
    [Fact]
    public void AVehicleMakesEnemyInfantryEvadeOrCrushesIt()
    {
        var map = CreateMap();
        var damage = new DamageResolver(map);
        Vehicle tank = AddVehicle(map, DirtBikeDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        tank.ApplyMovement(tank.Position, FixedVector2.FromPixels(1, 0), tank.BodyAngle);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 300, pixelY: 300);
        Infantry friend = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        FixedVector2 victimStart = victim.Position;

        var crush = new CrushSystem(map, damage);
        crush.AdvanceTick();

        Assert.True(
            victim.IsDestroyed || victim.Position != victimStart,
            "The enemy soldier neither evaded nor was run over.");
        Assert.False(friend.IsDestroyed, "A vehicle ran over its own infantry.");
    }

    /// <summary>
    /// Counts kills and losses on both sides of a fight.
    /// </summary>
    [Fact]
    public void TheScoreTableRecordsKillsAndLosses()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 99);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 340, pixelY: 300);
        victim.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, victim.Position);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);

        for (int tick = 1; tick <= 400 && !victim.IsDestroyed; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.True(victim.IsDestroyed);
        Assert.Equal(1, state.Production.Players[1].Kills);
        Assert.Equal(0, state.Production.Players[1].Losses);
        Assert.Equal(1, state.Production.Players[2].Losses);
        Assert.Equal(0, state.Production.Players[2].Kills);
    }

    /// <summary>
    /// Suppresses a direct projectile's damage when its firing entity is gone.
    /// </summary>
    [Fact]
    public void ADirectProjectileStopsDamagingAfterItsShooterIsGone()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 8080);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        Vehicle attacker = AddVehicle(
            map,
            GuardDroidDefinitionId,
            ownerId: 1,
            pixelX: 300,
            pixelY: 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 500, pixelY: 300);
        victim.ApplyDamage(201);
        victim.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, victim.Position);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        var combat = new CombatSystem(map, state.Production.Players);

        for (int tick = 0; tick < 20 && !map.Entities.OfType<Projectile>().Any(); tick++)
        {
            combat.AdvanceTick();
        }

        Assert.NotEmpty(map.Entities.OfType<Projectile>());
        int hitPointsBeforeImpact = victim.HitPoints;
        map.RemoveEntity(attacker);
        for (int tick = 0; tick < 40 && !victim.IsDestroyed; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.False(victim.IsDestroyed);
        Assert.Equal(hitPointsBeforeImpact, victim.HitPoints);
        Assert.Equal(0, state.Production.Players[1].Kills);
        Assert.Equal(0, state.Production.Players[2].Losses);
    }

    /// <summary>
    /// Carries promotion and the score table through a snapshot round trip.
    /// </summary>
    [Fact]
    public void VeterancyAndScoreSurviveASnapshotRoundTrip()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 4711);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 340, pixelY: 300);
        victim.ApplyDamage(victim.HitPoints - 1);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);

        for (int tick = 1; tick <= 200; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.True(attacker.Experience > 0, "The attacker earned no experience.");

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        DamageableEntity restoredAttacker = Assert.Single(
            restored.Map.Entities.OfType<DamageableEntity>(),
            entity => entity.Id == attacker.Id);
        Assert.Equal(attacker.Experience, restoredAttacker.Experience);
        Assert.Equal(attacker.VeteranRank, restoredAttacker.VeteranRank);
        Assert.Equal(
            state.Production.Players[1].Kills,
            restored.Production.Players[1].Kills);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Creates an empty open map with a fixed seed.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260822);
        return map;
    }

    /// <summary>Creates one infantry unit without adding it to a map.</summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The created unit.</returns>
    private static Infantry CreateUnit(int definitionId, int ownerId, int pixelX, int pixelY) =>
        new(
            FixedVector2.FromPixels(pixelX, pixelY),
            maximumHitPoints: 450,
            ownerId,
            definitionId,
            spriteId: 212);

    /// <summary>Adds one infantry unit at a pixel position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddUnit(GameMap map, int definitionId, int ownerId, int pixelX, int pixelY)
    {
        Infantry unit = CreateUnit(definitionId, ownerId, pixelX, pixelY);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adds one vehicle at a pixel position.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="definitionId">The vehicle definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added vehicle.</returns>
    private static Vehicle AddVehicle(
        GameMap map,
        int definitionId,
        int ownerId,
        int pixelX,
        int pixelY)
    {
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(pixelX, pixelY),
            maximumHitPoints: 750,
            ownerId,
            definitionId,
            spriteId: 230);
        map.AddEntity(vehicle);
        return vehicle;
    }

    /// <summary>Adds one modular vehicle, optionally carrying a demolition charge.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <param name="withDemolitionCharge">Whether the design includes the charge.</param>
    /// <returns>The added vehicle.</returns>
    private static Vehicle AddChassis(
        GameMap map,
        int ownerId,
        int pixelX,
        int pixelY,
        bool withDemolitionCharge)
    {
        Vehicle vehicle = AddVehicle(map, SmallChassisDefinitionId, ownerId, pixelX, pixelY);
        PrototypeSupportModules supportModules = withDemolitionCharge
            ? PrototypeSupportModules.Demolition
            : PrototypeSupportModules.None;
        var configuration = new PrototypeConfiguration(
            PrototypeChassisSize.Medium,
            weaponIndex: 0,
            supportModules);
        vehicle.RestoreProductionState(0, configuration.ToConfigurationWord());
        return vehicle;
    }

    /// <summary>Adds one cruising fighter at a pixel position.</summary>
    /// <param name="map">The map receiving the aircraft.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added aircraft.</returns>
    private static Aircraft AddFighter(GameMap map, int ownerId, int pixelX, int pixelY)
    {
        var aircraft = new Aircraft(
            FixedVector2.FromPixels(pixelX, pixelY),
            maximumHitPoints: 1000,
            ownerId,
            FighterDefinitionId,
            spriteId: 180)
        {
            Height = AircraftFlightRules.CruiseHeight,
        };
        aircraft.EnterFlightState(AircraftFlightState.Flying);
        map.AddEntity(aircraft);
        return aircraft;
    }
}
