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
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies animation-driven headless firing and raw veteran delays together.</summary>
public sealed class FiringCycleTests
{
    /// <summary>Tests the mount's timing override and the initial frame accumulator.</summary>
    [Theory]
    [InlineData(57, 0, 16)]
    [InlineData(57, 64, 16)]
    [InlineData(114, 64, 65)]
    [InlineData(114, 128, 65)]
    [InlineData(9, 64, 13)]
    public void FiringDurationMatchesOriginalAccumulator(int definition, byte angle, int steps)
    {
        Assert.Equal(steps, MuzzleCatalog.GetFiringDurationSteps(definition, 0, null, angle));
    }

    /// <summary>Empty initial frames delay the grenade, including after snapshot restoration.</summary>
    [Fact]
    public void GrenadierSnapshotBeforeFirstMuzzleDoesNotFireEarly()
    {
        (LockstepGameState state, Vehicle previous) = CreateBehemoth(0);
        state.Map.RemoveEntity(previous);
        var attacker = new Infantry(FixedVector2.FromPixels(176, 176), 450, 1, 9, 211);
        state.Map.AddEntity(attacker);
        attacker.AssignGroundAttack(FixedVector2.FromPixels(272, 176));
        var combat = new CombatSystem(state.Map);
        for (int tick = 0; tick < 5; tick++)
        {
            combat.AdvanceTick();
            Assert.Equal(0u, attacker.ShotSequence);
            Assert.True(attacker.IsFiring);
        }
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        combat.AdvanceTick();
        new CombatSystem(restored.Map).AdvanceTick();
        Assert.Equal(1u, attacker.ShotSequence);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        Assert.Equal(0, attacker.AttackCooldownTicks);
        CombatTestTiming.FinishAnimation(combat, attacker);
        Assert.InRange(attacker.AttackCooldownSteps, 75, 76);
    }

    /// <summary>A mounted prototype uses the module's raw delay and current veteran rank.</summary>
    [Theory]
    [InlineData(0, 53)]
    [InlineData(1, 46)]
    [InlineData(2, 38)]
    public void PrototypeReloadUsesRawModuleDelay(int rank, int expected)
    {
        (LockstepGameState state, Vehicle previous) = CreateBehemoth(0);
        state.Map.RemoveEntity(previous);
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Small, 18);
        MobileEntity attacker = UnitFactory.Create(UnitDefinitionCatalog.Get(133),
            FixedVector2.FromPixels(176, 176), 1, previous.Id, 0,
            configuration.ToConfigurationWord());
        attacker.RestoreCombatState(0, 0, 0, veteranRank: rank);
        state.Map.AddEntity(attacker);
        attacker.AssignGroundAttack(FixedVector2.FromPixels(272, 176));
        var combat = new CombatSystem(state.Map);
        CombatTestTiming.FireNext(combat, attacker);
        Assert.Equal(0, attacker.AttackCooldownTicks);
        CombatTestTiming.FinishAnimation(combat, attacker);
        Assert.InRange(attacker.AttackCooldownSteps, expected - 1, expected);
    }

    /// <summary>Checks the firing schedule independently of the simulation clock.</summary>
    [Fact]
    public void BehemothHasThreeGunEventsThenTwoRockets()
    {
        Assert.Equal(16, MuzzleCatalog.GetFiringDurationSteps(57, 0, null, 64));
        for (int tick = 0; tick <= 16; tick++)
        {
            int gunShots = MuzzleCatalog.GetFiringEvents(57, 0, null, 64, tick)
                .Sum(group => group.Count);
            int rockets = MuzzleCatalog.GetFiringEvents(57, 1, null, 64, tick)
                .Sum(group => group.Count);
            Assert.Equal(tick is 0 or 4 or 7 ? 1 : 0, gunShots);
            Assert.Equal(tick == 12 ? 2 : 0, rockets);
        }
    }

    /// <summary>Counts one shared volley step only after every muzzle frame has finished.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void MultiChannelAnimationFinishesBeforeVeteranCooldown(int rank)
    {
        (LockstepGameState state, Vehicle attacker) = CreateBehemoth(rank);
        var combat = new CombatSystem(state.Map);
        CombatDefinition definition = CombatDefinitionCatalog.Get(57);
        // Combat steps 0, 4, 7 and 12 carry the shots; step 16 ends the animation. The following one-step fire delay
        // can expire in the same 20-Hz tick.
        for (int tick = 0; tick < 11; tick++)
        {
            combat.AdvanceTick();
            Assert.True(attacker.IsFiring);
            Assert.Equal(0, attacker.VolleyShotIndex);
            Assert.Equal(0, attacker.AttackCooldownSteps);
        }
        Assert.Equal(5u, attacker.ShotSequence);
        combat.AdvanceTick();
        Assert.Equal(1, attacker.VolleyShotIndex);
        Assert.Equal(1, attacker.SecondaryVolleyShotIndex);
        Assert.Equal(0, attacker.AttackCooldownSteps);
        Assert.Equal(16, attacker.FiringSteps);
        Assert.Equal(6u, attacker.ShotSequence);
    }

    /// <summary>Restores before and after events without missing or repeating any projectile.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(13)]
    [InlineData(14)]
    public void MidAnimationSnapshotContinuesIdenticallyWithoutRenderer(int snapshotTick)
    {
        (LockstepGameState first, Vehicle attacker) = CreateBehemoth(2);
        for (int tick = 1; tick <= snapshotTick; tick++)
        {
            first.ApplyTick(tick, []);
        }
        LockstepGameState second = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(first));
        for (int tick = snapshotTick + 1; tick <= 80; tick++)
        {
            first.ApplyTick(tick, []);
            second.ApplyTick(tick, []);
            Assert.Equal(GameStateHasher.Compute(first), GameStateHasher.Compute(second));
        }
        Assert.True(attacker.ShotSequence >= 5);
    }

    /// <summary>A cancelled order cannot skip the remaining animation or its delay.</summary>
    [Fact]
    public void LostTargetStillFinishesAnimationAndStartsDelay()
    {
        (LockstepGameState state, Vehicle attacker) = CreateBehemoth(0);
        var combat = new CombatSystem(state.Map);
        combat.AdvanceTick();
        attacker.CancelActionAndMovement();
        CombatTestTiming.FinishAnimation(combat, attacker);
        Assert.Equal(1u, attacker.ShotSequence);
        Assert.Equal(1, attacker.VolleyShotIndex);
        Assert.Equal(0, attacker.AttackCooldownSteps); // The second substep consumed the one-step delay.
    }

    /// <summary>A promotion during the animation affects the delay selected at its end.</summary>
    [Fact]
    public void EndOfAnimationUsesCurrentRank()
    {
        (LockstepGameState state, Vehicle attacker) = CreateBehemoth(0);
        var combat = new CombatSystem(state.Map);
        combat.AdvanceTick();
        attacker.RestoreCombatState(0, 9, attacker.ShotSequence, veteranRank: 2,
            firingSteps: attacker.FiringSteps, firingStartAngle: attacker.FiringStartAngle,
            combatStepRemainder: attacker.CombatStepRemainder);
        CombatTestTiming.FinishAnimation(combat, attacker);
        Assert.InRange(attacker.AttackCooldownSteps, 7, 8); // Raw reload 20 reduced by 76/256 => eight steps.
    }

    /// <summary>Creates an aligned dual-channel shooter aiming at empty ground.</summary>
    private static (LockstepGameState State, Vehicle Attacker) CreateBehemoth(int rank)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 781);
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(781);
        state.AttachGameplayMap(map);
        var attacker = new Vehicle(FixedVector2.FromPixels(176, 176), 1200,
            ownerId: 1, definitionId: 57, spriteId: 230);
        attacker.RestorePersistentState(new Guid("11111111-1111-1111-1111-111111111111"));
        attacker.RestoreCombatState(0, 0, 0, veteranRank: rank);
        map.AddEntity(attacker);
        attacker.AssignGroundAttack(FixedVector2.FromPixels(336, 176));
        return (state, attacker);
    }
}
