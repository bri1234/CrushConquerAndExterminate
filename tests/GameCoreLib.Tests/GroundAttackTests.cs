/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Actions;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies an explicitly forced attack on a point of the map.</summary>
public sealed class GroundAttackTests
{
    /// <summary>The Remnants grenadier, whose arcing shell always damages an area.</summary>
    private const int GrenadierDefinitionId = 9;

    /// <summary>The Remnants machine gunner, a single-target weapon with a small blast.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants flak tower weapon, which engages aircraft only.</summary>
    private const int AntiAirWeaponId = 48;

    /// <summary>An order on bare ground is stored on the unit without a target entity.</summary>
    [Fact]
    public void OrderIsStoredWithoutATargetEntity()
    {
        (LockstepGameState state, Infantry attacker) = CreateState(GrenadierDefinitionId);
        FixedVector2 point = TilePosition(8, 5);

        GameCommand command = GameCommand.AttackGround(1, 1, attacker.Id, point);

        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(1, [command]);

        Assert.Equal(UnitActionKind.Attack, attacker.PendingActionKind);
        Assert.Null(attacker.TargetEntityId);
        Assert.Equal(point, attacker.AttackGroundPosition);
    }

    /// <summary>An order outside the map and one from an unarmed unit are refused.</summary>
    [Fact]
    public void InvalidGroundOrdersAreRefused()
    {
        (LockstepGameState state, Infantry attacker) = CreateState(GrenadierDefinitionId);

        Assert.False(state.IsCommandValid(
            GameCommand.AttackGround(1, 1, attacker.Id, FixedVector2.FromPixels(-1, 0))));
        Assert.False(state.IsCommandValid(
            GameCommand.AttackGround(1, 2, attacker.Id, TilePosition(4_000, 4_000))));
        Assert.False(state.IsCommandValid(
            GameCommand.AttackGround(1, 3, Guid.NewGuid(), TilePosition(8, 5))));
        Assert.False(state.IsCommandValid(
            GameCommand.AttackGround(2, 4, attacker.Id, TilePosition(8, 5))));
    }

    /// <summary>A unit ordered onto a point shoots at it.</summary>
    [Fact]
    public void OrderedUnitFiresAtThePoint()
    {
        GameMap map = CreateMap();
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        FixedVector2 point = TilePosition(8, 5);
        attacker.AssignGroundAttack(point);

        CombatTestTiming.FireNext(new CombatSystem(map), attacker);

        Projectile shot = Assert.Single(map.Entities.OfType<Projectile>());
        Assert.Equal(Guid.Empty, shot.TargetEntityId);
        Assert.False(shot.HasEntityTarget);
        Assert.Equal(attacker.Id, shot.ShooterId);
        Assert.True(
            SplashDamage.IsWithinRadius(point, shot.TargetPosition, radius: 32, sizeClass: 0),
            $"The shell was aimed at {shot.TargetPosition} instead of near {point}.");
    }

    /// <summary>Whoever stands in the blast of a ground shot takes damage.</summary>
    [Fact]
    public void BystanderInTheBlastTakesDamage()
    {
        GameMap map = CreateMap();
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry bystander = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 8, tileY: 5);
        attacker.AssignGroundAttack(TilePosition(8, 5));
        var combat = new CombatSystem(map);

        for (int tick = 0; tick < 60 && bystander.HitPoints == bystander.MaximumHitPoints; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.True(
            bystander.HitPoints < bystander.MaximumHitPoints,
            "Nobody standing on the target point was ever hit.");
    }

    /// <summary>
    /// A single-target weapon damages the ground it was aimed at as well.
    /// </summary>
    [Fact]
    public void SingleTargetWeaponFallsBackToItsBlast()
    {
        GameMap map = CreateMap();
        Infantry attacker = AddUnit(map, GunnerDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry bystander = AddUnit(map, GunnerDefinitionId, ownerId: 2, tileX: 6, tileY: 5);
        attacker.AssignGroundAttack(bystander.Position);
        var combat = new CombatSystem(map);

        Assert.Equal(ProjectileKind.Hitscan, WeaponCatalog.Get(4).Kind);
        Assert.False(WeaponCatalog.Get(4).AlwaysDamagesArea);

        for (int tick = 0; tick < 60 && bystander.HitPoints == bystander.MaximumHitPoints; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.True(
            bystander.HitPoints < bystander.MaximumHitPoints,
            "The single-target weapon left the ground it was aimed at untouched.");
    }

    /// <summary>An oil source on the target point catches fire.</summary>
    [Fact]
    public void OilSourceOnThePointCatchesFire()
    {
        GameMap map = CreateMap();
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        var oilPatch = new OilPatch(TilePosition(8, 5), ownerId: 0, spriteId: 16);
        oilPatch.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000016"));
        map.AddEntity(oilPatch);
        attacker.AssignGroundAttack(oilPatch.Position);
        var combat = new CombatSystem(map);

        for (int tick = 0; tick < 60 && !oilPatch.IsBurning; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.True(oilPatch.IsBurning);
    }

    /// <summary>An order on empty ground survives, because nothing can take its target away.</summary>
    [Fact]
    public void OrderOnEmptyGroundKeepsFiring()
    {
        GameMap map = CreateMap();
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        attacker.AssignGroundAttack(TilePosition(8, 5));
        var combat = new CombatSystem(map);
        var movement = new CombatMovementController(map);

        for (int tick = 0; tick < 200; tick++)
        {
            movement.PrepareTick();
            combat.AdvanceTick();
        }

        Assert.Equal(UnitActionKind.Attack, attacker.PendingActionKind);
        Assert.Equal(TilePosition(8, 5), attacker.AttackGroundPosition);
        Assert.True(attacker.ShotSequence > 1, "The unit stopped firing at the point.");
    }

    /// <summary>A unit out of range walks towards the point it was ordered onto.</summary>
    [Fact]
    public void UnitApproachesAnOutOfRangePoint()
    {
        GameMap map = CreateMap();
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, tileX: 2, tileY: 2);
        FixedVector2 point = TilePosition(20, 20);
        attacker.AssignGroundAttack(point);

        new CombatMovementController(map).PrepareTick();

        Assert.Equal(UnitActionKind.Attack, attacker.PendingActionKind);
        Assert.Equal(point, attacker.Destination);
    }

    /// <summary>A weapon built for aircraft alone refuses to fire at the ground.</summary>
    [Fact]
    public void AntiAirWeaponRefusesTheGround()
    {
        GameMap map = CreateMap();
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        var evaluator = new AttackEvaluator(new LineOfSight(map));

        AttackReadiness readiness = evaluator.EvaluateOrderedAttack(
            attacker,
            CombatDefinitionCatalog.Get(GrenadierDefinitionId),
            WeaponCatalog.Get(AntiAirWeaponId),
            AttackTarget.OnGround(TilePosition(6, 5)));

        Assert.True(WeaponCatalog.Get(AntiAirWeaponId).Flags.HasFlag(WeaponFlags.AirTargetsOnly));
        Assert.Equal(AttackReadiness.WrongDomain, readiness);
    }

    /// <summary>The aim point round-trips through the entity document.</summary>
    [Fact]
    public void GroundOrderRoundTripsThroughEntityDocument()
    {
        GameMap map = CreateMap();
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        attacker.AssignGroundAttack(TilePosition(8, 5));

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(attacker);
        Infantry restored = Assert.IsType<Infantry>(GameLevelArchiveData.CreateEntity(document));

        Assert.NotNull(document.AttackGroundPosition);
        Assert.Null(document.TargetEntityId);
        Assert.Equal(UnitActionKind.Attack, restored.PendingActionKind);
        Assert.Null(restored.TargetEntityId);
        Assert.Equal(TilePosition(8, 5), restored.AttackGroundPosition);
    }

    /// <summary>The aim point takes part in the deterministic snapshot and its hash.</summary>
    [Fact]
    public void GroundOrderParticipatesInSnapshotAndHash()
    {
        (LockstepGameState state, Infantry attacker) = CreateState(GrenadierDefinitionId);
        attacker.AssignGroundAttack(TilePosition(8, 5));

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Infantry restoredAttacker = Assert.Single(
            restored.Map.Entities.OfType<Infantry>(),
            unit => unit.Id == attacker.Id);

        Assert.Equal(TilePosition(8, 5), restoredAttacker.AttackGroundPosition);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        restoredAttacker.AssignGroundAttack(TilePosition(9, 5));
        Assert.NotEqual(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>The pointer resolves a ground attack for every armed selected unit.</summary>
    [Fact]
    public void PointerResolvesAGroundAttack()
    {
        GameMap map = CreateMap();
        Infantry armed = AddUnit(map, GrenadierDefinitionId, ownerId: 1, tileX: 5, tileY: 5);
        Infantry foreign = AddUnit(map, GrenadierDefinitionId, ownerId: 2, tileX: 6, tileY: 5);
        FixedVector2 point = TilePosition(8, 5);

        UnitActionTarget action = Assert.IsType<UnitActionTarget>(
            UnitActionTargetResolver.ResolveGroundAttack([armed, foreign], 1, point));

        Assert.Equal(UnitActionKind.Attack, action.Kind);
        Assert.Equal(Guid.Empty, action.TargetEntityId);
        Assert.Equal(point, action.GroundPosition);
        Assert.Equal([armed.Id], action.ActorIds);
        Assert.Null(UnitActionTargetResolver.ResolveGroundAttack([foreign], 1, point));
    }

    /// <summary>Creates a lockstep state holding one armed unit of player one.</summary>
    private static (LockstepGameState State, Infantry Attacker) CreateState(int definitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 20260829);
        GameMap map = CreateMap();
        state.AttachGameplayMap(map);
        return (state, AddUnit(map, definitionId, ownerId: 1, tileX: 5, tileY: 5));
    }

    /// <summary>Creates an empty map wide enough for a shot across it.</summary>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260829);
        return map;
    }

    /// <summary>Adds one infantry unit at a tile position.</summary>
    /// <remarks>
    /// The identifier is pinned instead of being left to <see cref="Guid.NewGuid"/>. The map
    /// seeds every entity's random stream from the match seed together with that identifier,
    /// and <see cref="CombatScatter"/> draws the scatter of each shot from the stream, so a
    /// random identifier leaves the shot pattern undefined even though the map has a fixed
    /// seed. Measured over three hundred runs, an aimed shot then missed for a whole test in
    /// eighteen of them, and in none once the identifiers were pinned.
    /// </remarks>
    private static Infantry AddUnit(GameMap map, int definitionId, int ownerId, int tileX, int tileY)
    {
        var unit = new Infantry(
            TilePosition(tileX, tileY),
            maximumHitPoints: 450,
            ownerId,
            definitionId,
            spriteId: 212);

        // The stream is seeded when the entity joins the map, so the identifier has to be in
        // place before that happens.
        unit.RestorePersistentState(CreateEntityId(map.Entities.Count + 1));
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Builds the deterministic identifier of the nth entity added to a test map.</summary>
    /// <param name="idValue">The one-based position in the order the entities are added.</param>
    /// <returns>The identifier of that entity.</returns>
    private static Guid CreateEntityId(int idValue) =>
        new($"00000000-0000-0000-0000-{idValue:D12}");

    /// <summary>Converts a tile coordinate to its world position.</summary>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            tileX * MapTile.WidthInPixels,
            tileY * MapTile.HeightInPixels);
}
