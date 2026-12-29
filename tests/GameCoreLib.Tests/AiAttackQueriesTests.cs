/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies fog-of-war-safe combat planning queries for computer players.</summary>
public sealed class AiAttackQueriesTests
{
    /// <summary>Verifies that visible targets are evaluated with channel cooldown state.</summary>
    [Fact]
    public void VisibleTargetExposesEveryUsableChannel()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry attacker = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        Infantry target = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            5,
            4,
            2);
        attacker.AttackCooldownTicks = 3;

        AiAttackEvaluation evaluation = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateAttack(attacker.Id, target.Id);

        Assert.Equal(AiAttackEvaluationStatus.Available, evaluation.Status);
        Assert.True(evaluation.CanIssueOrder);
        Assert.True(evaluation.CanDamageTarget);
        AiAttackChannelEvaluation channel = Assert.Single(evaluation.Channels);
        Assert.Equal(AttackReadiness.Ready, channel.Readiness);
        Assert.Equal(3, channel.CooldownTicks);
        Assert.False(channel.CanFireNow);
    }

    /// <summary>Verifies that a target hidden by line-of-sight fog cannot be probed by identifier.</summary>
    [Fact]
    public void HiddenTargetIsUnavailable()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        Infantry attacker = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        Infantry hidden = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            40,
            40,
            2);
        state.FogOfWar.Update(state.Map, state.Match);

        AiAttackEvaluation evaluation = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateAttack(attacker.Id, hidden.Id);

        Assert.Equal(AiAttackEvaluationStatus.TargetUnavailable, evaluation.Status);
        Assert.Empty(evaluation.Channels);
        Assert.False(evaluation.CanIssueOrder);
    }

    /// <summary>Verifies that hidden intermediate tiles cannot reveal line-of-sight blockers.</summary>
    [Fact]
    public void HiddenFiringLineIsReportedAsUnknown()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        Infantry attacker = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            40,
            39,
            2);
        Infantry target = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            40,
            40,
            3);
        state.FogOfWar.Update(state.Map, state.Match);

        AiAttackEvaluation evaluation = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateAttack(attacker.Id, target.Id);

        Assert.Equal(AiAttackEvaluationStatus.LineOfSightUnknown, evaluation.Status);
        Assert.Empty(evaluation.Channels);
        Assert.True(evaluation.CanIssueOrder);
    }

    /// <summary>Verifies that ground attacks report invalid map positions explicitly.</summary>
    [Fact]
    public void GroundAttackRejectsPositionOutsideMap()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry attacker = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);

        AiAttackEvaluation evaluation = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateGroundAttack(attacker.Id, FixedVector2.FromPixels(-1, 0));

        Assert.Equal(AiAttackEvaluationStatus.PositionOutsideMap, evaluation.Status);
        Assert.False(evaluation.CanIssueOrder);
    }

    /// <summary>Verifies that a visible entity crossing the map edge cannot break an AI query.</summary>
    [Fact]
    public void VisibleTargetOutsideMapReportsUnknownFiringLine()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry attacker = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        Infantry target = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            30,
            -1,
            2);

        AiAttackEvaluation evaluation = AiTestScenario.CreateWorldView(state, 1)
            .Spatial
            .EvaluateAttack(attacker.Id, target.Id);

        Assert.Equal(AiAttackEvaluationStatus.LineOfSightUnknown, evaluation.Status);
        Assert.Empty(evaluation.Channels);
    }
}
