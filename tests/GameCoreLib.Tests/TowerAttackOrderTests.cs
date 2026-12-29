/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies tower attack orders from selection through combat and persistence.</summary>
public sealed class TowerAttackOrderTests
{
    /// <summary>Includes owned operational towers and mobile fighters in the same attack.</summary>
    [Fact]
    public void MixedSelectionAttacksWithEligibleActorsOnly()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Tower foreign = AddTower(state.Map, ownerId: 2);
        Tower constructing = AddTower(state.Map);
        constructing.EnterState(StructureState.Constructing, Fixed64.Zero);
        Tower destroyed = AddTower(state.Map);
        destroyed.ApplyDamage(destroyed.MaximumHitPoints);
        Infantry unit = AddUnit(state.Map, ownerId: 1);
        Infantry technician = AddUnit(state.Map, ownerId: 1, definitionId: 23);
        Infantry enemy = AddUnit(state.Map);
        GameEntity[] selection = [tower, foreign, constructing, destroyed, technician, unit];

        UnitActionTarget action = Assert.IsType<UnitActionTarget>(
            UnitActionTargetResolver.Resolve(selection, 1, enemy));

        Assert.Equal(UnitActionKind.Attack, action.Kind);
        Assert.Equal(new[] { tower.Id, unit.Id }.Order(), action.ActorIds);
        state.ApplyTick(1, [
            GameCommand.Attack(1, 1, action.ActorIds[0], enemy.Id),
            GameCommand.Attack(1, 2, action.ActorIds[1], enemy.Id),
        ]);

        Assert.Equal(enemy.Id, tower.OrderedTargetEntityId);
        Assert.Equal(enemy.Id, unit.TargetEntityId);
    }

    /// <summary>Rejects foreign, unfinished, dead, and self-targeting tower commands.</summary>
    [Fact]
    public void InvalidTowerAttackOrdersAreRejected()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry enemy = AddUnit(state.Map);
        GameCommand attack = GameCommand.Attack(1, 1, tower.Id, enemy.Id);

        Assert.True(state.IsCommandValid(attack));
        Assert.False(state.IsCommandValid(GameCommand.Attack(1, 1, tower.Id, tower.Id)));
        tower.OwnerId = 2;
        Assert.False(state.IsCommandValid(attack));
        tower.OwnerId = 1;
        tower.EnterState(StructureState.Constructing, Fixed64.Zero);
        Assert.False(state.IsCommandValid(attack));
        tower.EnterState(StructureState.Operational, Fixed64.FromInt32(1));
        tower.ApplyDamage(tower.MaximumHitPoints);
        Assert.False(state.IsCommandValid(attack));
    }

    /// <summary>Switches from an automatic enemy to the player's chosen unit or building and fires at it.</summary>
    /// <param name="targetBuilding">Whether the ordered target is a building.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrderedTargetOverridesAnAutomaticTarget(bool targetBuilding)
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry automatic = AddUnit(state.Map);
        GameEntity ordered;
        if (targetBuilding)
        {
            ordered = StructureFactory.Create(BuildingDefinitionCatalog.Get(75),
                FixedVector2.FromPixels(352, 288), ownerId: 2);
            state.Map.AddEntity(ordered);
        }
        else
        {
            ordered = AddUnit(state.Map, x: 352, y: 288);
        }
        var combat = new CombatSystem(state.Map);
        combat.AdvanceTick();
        Assert.Equal(automatic.Id, tower.TargetEntityId);

        new GameCommandExecutor(state.Map, state.Production, state.Match)
            .ApplyCommand(GameCommand.Attack(1, 1, tower.Id, ordered.Id));
        CombatTestTiming.FireNext(combat, tower);

        Assert.Equal(ordered.Id, tower.TargetEntityId);
        Assert.Equal(ordered.Id, Assert.Single(state.Map.Entities.OfType<Projectile>()).TargetEntityId);
        Assert.Equal(FixedVector2.FromPixels(160, 160), tower.Position);
    }

    /// <summary>Keeps an unreachable order while defending, then resumes it when the target returns.</summary>
    [Fact]
    public void OutOfRangeOrderFallsBackAndReturnsToTheOrderedTarget()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry automatic = AddUnit(state.Map);
        Infantry ordered = AddUnit(state.Map, x: 1000, y: 800);
        tower.AssignAttack(ordered.Id);
        var combat = new CombatSystem(state.Map);

        combat.AdvanceTick();

        Assert.Equal(ordered.Id, tower.OrderedTargetEntityId);
        Assert.Equal(automatic.Id, tower.TargetEntityId);
        ordered.Position = FixedVector2.FromPixels(352, 288);
        combat.AdvanceTick();

        Assert.Equal(ordered.Id, tower.TargetEntityId);
        ordered.Position = FixedVector2.FromPixels(1000, 800);
        combat.AdvanceTick();

        Assert.Equal(ordered.Id, tower.OrderedTargetEntityId);
        Assert.Equal(automatic.Id, tower.TargetEntityId);
    }

    /// <summary>Releases a destroyed order and continues automatic defence.</summary>
    [Fact]
    public void DestroyedOrderedTargetIsForgotten()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry automatic = AddUnit(state.Map);
        Infantry ordered = AddUnit(state.Map, x: 352, y: 288);
        tower.AssignAttack(ordered.Id);
        ordered.ApplyDamage(ordered.MaximumHitPoints);

        new CombatSystem(state.Map).AdvanceTick();

        Assert.Null(tower.OrderedTargetEntityId);
        Assert.Equal(automatic.Id, tower.TargetEntityId);
    }

    /// <summary>Clears a vanished manual target without throwing away a separate automatic target.</summary>
    [Fact]
    public void SanitizerRemovesAVanishedOrderedTarget()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry automatic = AddUnit(state.Map);
        tower.AssignAttack(Guid.NewGuid());
        tower.TargetEntityId = automatic.Id;

        Assert.Equal(1, EntityReferenceSanitizer.Sanitize(state.Map));
        Assert.Null(tower.OrderedTargetEntityId);
        Assert.Equal(automatic.Id, tower.TargetEntityId);
    }

    /// <summary>Uses the existing forced-attack path for a friendly target, excluding the tower itself.</summary>
    [Fact]
    public void ForcedAttackOnAnOwnedUnitFires()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry target = AddUnit(state.Map, ownerId: 1);
        UnitActionTarget action = Assert.IsType<UnitActionTarget>(
            UnitActionTargetResolver.ResolveForcedAttack([tower, target], 1, target));
        Assert.Equal([tower.Id], action.ActorIds);
        Assert.Null(UnitActionTargetResolver.ResolveForcedAttack([tower], 1, tower));
        Assert.Null(UnitActionTargetResolver.Resolve([tower], 1, target));

        new GameCommandExecutor(state.Map, state.Production, state.Match)
            .ApplyCommand(GameCommand.Attack(1, 1, tower.Id, target.Id));
        CombatTestTiming.FireNext(new CombatSystem(state.Map), tower);

        Assert.Equal(target.Id, Assert.Single(state.Map.Entities.OfType<Projectile>()).TargetEntityId);
    }

    /// <summary>Accepts ground attacks and replaces them with a subsequent entity attack.</summary>
    [Fact]
    public void GroundAttackFiresAndCanBeReplaced()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry enemy = AddUnit(state.Map, x: 352, y: 288);
        FixedVector2 position = FixedVector2.FromPixels(352, 160);
        UnitActionTarget action = Assert.IsType<UnitActionTarget>(
            UnitActionTargetResolver.ResolveGroundAttack([tower], 1, position));
        Assert.Equal([tower.Id], action.ActorIds);
        Assert.True(state.IsCommandValid(GameCommand.AttackGround(1, 1, tower.Id, position)));
        var executor = new GameCommandExecutor(state.Map, state.Production, state.Match);

        executor.ApplyCommand(GameCommand.AttackGround(1, 1, tower.Id, position));
        CombatTestTiming.FireNext(new CombatSystem(state.Map), tower);

        Assert.Equal(position, tower.AttackGroundPosition);
        Assert.Null(tower.TargetEntityId);
        Projectile shot = Assert.Single(state.Map.Entities.OfType<Projectile>());
        Assert.Equal(Guid.Empty, shot.TargetEntityId);
        // The projectile keeps the normal weapon scatter around the ordered point.
        Assert.InRange(CombatGeometry.ToPixels(shot.TargetPosition.X - position.X), -8, 7);
        Assert.InRange(CombatGeometry.ToPixels(shot.TargetPosition.Y - position.Y), -8, 7);

        executor.ApplyCommand(GameCommand.Attack(1, 2, tower.Id, enemy.Id));

        Assert.Null(tower.AttackGroundPosition);
        Assert.Equal(enemy.Id, tower.OrderedTargetEntityId);
        executor.ApplyCommand(GameCommand.AttackGround(1, 3, tower.Id, position));
        Assert.Null(tower.OrderedTargetEntityId);
        Assert.Equal(position, tower.AttackGroundPosition);
    }

    /// <summary>Stops sustained ground fire and leaves the tower ready to defend itself.</summary>
    [Fact]
    public void StopEndsGroundFireAndRestoresAutomaticDefence()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        FixedVector2 position = FixedVector2.FromPixels(352, 160);
        state.ApplyTick(1, [GameCommand.AttackGround(1, 1, tower.Id, position)]);
        var combat = new CombatSystem(state.Map);
        CombatTestTiming.FireNext(combat, tower);
        uint shots = tower.ShotSequence;

        state.ApplyTick(2, [GameCommand.StopMovement(1, 2, tower.Id)]);

        Assert.Null(tower.AttackGroundPosition);
        for (int tick = 0; tick < 100; tick++)
        {
            combat.AdvanceTick();
        }
        Assert.Equal(shots, tower.ShotSequence);

        Infantry enemy = AddUnit(state.Map);
        CombatTestTiming.FireNext(combat, tower);
        Assert.Equal(enemy.Id, tower.TargetEntityId);
    }

    /// <summary>Releases a friendly target when its tower receives a stop command.</summary>
    [Fact]
    public void StopEndsForcedAttackOnOwnedUnit()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry target = AddUnit(state.Map, ownerId: 1);
        state.ApplyTick(1, [GameCommand.Attack(1, 1, tower.Id, target.Id)]);
        Assert.Equal(target.Id, tower.TargetEntityId);

        state.ApplyTick(2, [GameCommand.StopMovement(1, 2, tower.Id)]);

        Assert.Null(tower.OrderedTargetEntityId);
        Assert.Null(tower.TargetEntityId);
    }

    /// <summary>Only the owner of a live operational tower can stop its attack.</summary>
    [Fact]
    public void StopRequiresAnOwnedOperationalTower()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        GameCommand stop = GameCommand.StopMovement(1, 1, tower.Id);

        Assert.True(state.IsCommandValid(stop));
        Assert.False(state.IsCommandValid(GameCommand.StopMovement(2, 1, tower.Id)));
        tower.EnterState(StructureState.Constructing, Fixed64.Zero);
        Assert.False(state.IsCommandValid(stop));
        tower.EnterState(StructureState.Operational, Fixed64.FromInt32(1));
        tower.ApplyDamage(tower.MaximumHitPoints);
        Assert.False(state.IsCommandValid(stop));
    }

    /// <summary>An anti-air-only tower cannot fire at the ground despite an explicit order.</summary>
    [Fact]
    public void AntiAirTowerDoesNotFireAtGroundTargets()
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map, definitionId: 109);
        Infantry target = AddUnit(state.Map);
        tower.AssignAttack(target.Id);
        var combat = new CombatSystem(state.Map);

        for (int tick = 0; tick < 20; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.Equal(target.Id, tower.OrderedTargetEntityId);
        Assert.Equal(0u, tower.ShotSequence);
        tower.AssignGroundAttack(target.Position);
        for (int tick = 0; tick < 20; tick++)
        {
            combat.AdvanceTick();
        }
        Assert.Equal(0u, tower.ShotSequence);
    }

    /// <summary>Stops tower orders against a newly allied player on both sides.</summary>
    [Fact]
    public void FormingAnAllianceCancelsTowerOrders()
    {
        LockstepGameState state = CreateState();
        Tower first = AddTower(state.Map);
        Tower second = AddTower(state.Map, ownerId: 2);
        AddUnit(state.Map, ownerId: 3, x: 1000, y: 800);
        first.AssignAttack(second.Id);
        second.AssignAttack(first.Id);
        var executor = new GameCommandExecutor(state.Map, state.Production, state.Match);

        executor.ApplyCommand(GameCommand.DeclareAlliance(1, 1, 2));
        executor.ApplyCommand(GameCommand.DeclareAlliance(2, 1, 1));

        Assert.True(state.Match.AreAllied(1, 2));
        Assert.Null(first.OrderedTargetEntityId);
        Assert.Null(second.OrderedTargetEntityId);
    }

    /// <summary>A tower's forced attack breaks an alliance while an ally's buildings stay protected.</summary>
    [Fact]
    public void ForcedAttackOnAnAlliedUnitEndsTheAlliance()
    {
        LockstepGameState state = CreateState();
        state.ConfigureMatch(new Dictionary<int, int> { [1] = 1, [2] = 1, [3] = 2 },
            MultiplayerVictoryMode.DeathMatch);
        Tower tower = AddTower(state.Map);
        Tower alliedTower = AddTower(state.Map, ownerId: 2);
        Infantry target = AddUnit(state.Map);
        GameCommand attack = GameCommand.Attack(1, 1, tower.Id, target.Id);
        Assert.True(state.IsCommandValid(attack));
        Assert.False(state.IsCommandValid(GameCommand.Attack(1, 1, tower.Id, alliedTower.Id)));
        Assert.Null(UnitActionTargetResolver.ResolveForcedAttack([tower], 1, alliedTower, state.Match));

        new GameCommandExecutor(state.Map, state.Production, state.Match).ApplyCommand(attack);

        Assert.False(state.Match.AreAllied(1, 2));
        Assert.Equal(target.Id, tower.OrderedTargetEntityId);
    }

    /// <summary>Persists the order independently of an automatic target and includes it in state hashes.</summary>
    /// <param name="groundAttack">Whether to persist a ground order instead of an entity order.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdersSurviveSnapshotsAndAffectTheHash(bool groundAttack)
    {
        LockstepGameState state = CreateState();
        Tower tower = AddTower(state.Map);
        Infantry automatic = AddUnit(state.Map);
        Infantry ordered = AddUnit(state.Map, x: 1000, y: 800);
        tower.TargetEntityId = automatic.Id;
        ulong before = GameStateHasher.Compute(state);
        if (groundAttack)
        {
            tower.AssignGroundAttack(ordered.Position);
        }
        else
        {
            tower.AssignAttack(ordered.Id);
        }
        tower.TargetEntityId = automatic.Id;
        Assert.NotEqual(before, GameStateHasher.Compute(state));

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Tower restoredTower = Assert.Single(restored.Map.Entities.OfType<Tower>());

        Assert.Equal(tower.OrderedTargetEntityId, restoredTower.OrderedTargetEntityId);
        Assert.Equal(tower.AttackGroundPosition, restoredTower.AttackGroundPosition);
        Assert.Equal(automatic.Id, restoredTower.TargetEntityId);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        for (int tick = 1; tick <= 5; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
            Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        }
    }

    /// <summary>Rejects contradictory attack orders in a tower document.</summary>
    [Fact]
    public void ArchiveRejectsAnEntityAndGroundOrderTogether()
    {
        Tower tower = AddTower(new GameMap(64, 64));
        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(tower);
        document.OrderedTargetEntityId = Guid.NewGuid();
        document.AttackGroundPosition = VectorDocument.FromVector(FixedVector2.FromPixels(352, 160));

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateEntity(document));
    }

    /// <summary>Rejects dangling and self-referencing manual orders even without a current target.</summary>
    /// <param name="targetSelf">Whether to reference the tower itself instead of a missing entity.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArchiveRejectsInvalidOrderedReferences(bool targetSelf)
    {
        var map = new GameMap(64, 64);
        Tower tower = AddTower(map);
        tower.AssignAttack(targetSelf ? tower.Id : Guid.NewGuid());

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.ValidateEntityTargets(
            map.Entities, map.Entities.Select(entity => entity.Id).ToHashSet()));
    }

    /// <summary>Keeps tower-only orders out of other entity families.</summary>
    /// <param name="kind">The entity family being read.</param>
    [Theory]
    [InlineData("building")]
    [InlineData("infantry")]
    [InlineData("oil")]
    [InlineData("visual")]
    public void ArchiveRejectsTowerOrdersOnOtherEntities(string kind)
    {
        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(EntityArchiveFixtures.Create(kind));
        document.OrderedTargetEntityId = Guid.NewGuid();

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateEntity(document));
    }

    /// <summary>Creates a fog-free state with three independent players.</summary>
    private static LockstepGameState CreateState() => LockstepGameState.CreateInitialState(3, 42);

    /// <summary>Adds an operational defensive tower to a map.</summary>
    private static Tower AddTower(GameMap map, int ownerId = 1, int definitionId = 103)
    {
        var tower = (Tower)StructureFactory.Create(BuildingDefinitionCatalog.Get(definitionId),
            FixedVector2.FromPixels(160, 160), ownerId);
        map.AddEntity(tower);
        return tower;
    }

    /// <summary>Adds a stationary infantry target with enough hit points for firing tests.</summary>
    private static Infantry AddUnit(GameMap map, int ownerId = 2, int x = 352, int y = 160, int definitionId = 6)
    {
        var unit = new Infantry(FixedVector2.FromPixels(x, y), 3000, ownerId, definitionId,
            UnitDefinitionCatalog.Get(definitionId).SpriteId);
        map.AddEntity(unit);
        return unit;
    }
}
