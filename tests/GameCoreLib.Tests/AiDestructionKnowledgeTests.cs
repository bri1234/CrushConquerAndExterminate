/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies that sparse AI decisions receive persistent death evidence without hidden-state leakage.</summary>
public sealed class AiDestructionKnowledgeTests
{
    /// <summary>A real visible combat death survives corpse removal and canonical snapshot restoration.</summary>
    [Fact]
    public void WitnessedCombatDeathSurvivesRemovalAndSnapshot()
    {
        var state = LockstepGameState.CreateInitialState(2, 42, fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        AiTestScenario.AddVehicle(state.Map, 42, 1, 4, 4, 1);
        AiTestScenario.AddVehicle(state.Map, 42, 2, 50, 50, 2);
        AiTestScenario.AddInfantry(state.Map, 6, 1, 10, 10, 1);
        var victim = AiTestScenario.AddInfantry(state.Map, 6, 2, 12, 10, 2);
        victim.ApplyDamage(victim.MaximumHitPoints - 1);
        for (int tick = 0; tick < 500 && !victim.IsDestroyed; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.True(victim.IsDestroyed);
        state.Map.RemoveEntity(victim);
        for (int tick = 0; tick < 100; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        var observation = AiTestScenario.CreateWorldView(state, 1);
        Assert.Contains(victim.Id, observation.ObservedDestroyedEntityIds);
        Assert.DoesNotContain(observation.VisibleEnemyUnitObservations, unit => unit.Id == victim.Id);
        var restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        Assert.Contains(victim.Id, AiTestScenario.CreateWorldView(restored, 1).ObservedDestroyedEntityIds);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>A remote real death seen by other players is never disclosed to an observer without sight.</summary>
    [Fact]
    public void HiddenCombatDeathIsNotDisclosed()
    {
        var state = LockstepGameState.CreateInitialState(3, 42, fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        AiTestScenario.AddVehicle(state.Map, 42, 1, 4, 4, 1);
        AiTestScenario.AddVehicle(state.Map, 42, 2, 40, 50, 2);
        AiTestScenario.AddVehicle(state.Map, 42, 3, 55, 55, 3);
        AiTestScenario.AddInfantry(state.Map, 6, 3, 45, 40, 1);
        var victim = AiTestScenario.AddInfantry(state.Map, 6, 2, 47, 40, 2);
        victim.ApplyDamage(victim.MaximumHitPoints - 1);
        for (int tick = 0; tick < 500 && !victim.IsDestroyed; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.True(victim.IsDestroyed);
        Assert.DoesNotContain(victim.Id, AiTestScenario.CreateWorldView(state, 1).ObservedDestroyedEntityIds);
        Assert.Contains(victim.Id, AiTestScenario.CreateWorldView(state, 3).ObservedDestroyedEntityIds);
    }

    /// <summary>Disappearance alone, including removal of a living entity, is not evidence of death.</summary>
    [Fact]
    public void RemovingLivingContactDoesNotRecordDeath()
    {
        var state = AiTestScenario.CreateState();
        AiTestScenario.AddVehicle(state.Map, 42, 1, 4, 4, 1);
        var contact = AiTestScenario.AddVehicle(state.Map, 42, 2, 40, 40, 2);
        state.Map.RemoveEntity(contact);
        state.ApplyTick(1, []);
        Assert.Empty(AiTestScenario.CreateWorldView(state, 1).ObservedDestroyedEntityIds);
    }
}
