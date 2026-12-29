/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies transport rule queries exposed to computer players.</summary>
public sealed class AiTransportQueriesTests
{
    /// <summary>Verifies capacity, occupancy, readiness, and stable passenger ordering.</summary>
    [Fact]
    public void OwnedTransportStateIsCompleteAndImmutable()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        MobileEntity transporter = UnitFactory.Create(
            UnitDefinitionCatalog.Get(130),
            AiTestScenario.CellPosition(8, 8),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0);
        Infantry second = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            7,
            8,
            2);
        Infantry first = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            6,
            8,
            1);
        state.Map.AddEntity(transporter);
        first.SetContainerEntityId(transporter.Id);
        second.SetContainerEntityId(transporter.Id);

        AiTransportState transport = Assert.IsType<AiTransportState>(
            AiTestScenario.CreateWorldView(state, 1).Transport.GetState(transporter.Id));

        Assert.Equal(10, transport.Capacity);
        Assert.Equal(2, transport.UsedCapacity);
        Assert.Equal(8, transport.FreeCapacity);
        Assert.True(transport.IsReadyToTransfer);
        Assert.Equal(new[] { first.Id, second.Id }.Order(), transport.PassengerIds);
        Assert.Throws<NotSupportedException>(() =>
            ((IList<Guid>)transport.PassengerIds).Add(Guid.NewGuid()));
    }

    /// <summary>Verifies that boarding uses the simulation's compatibility and ownership rules.</summary>
    [Fact]
    public void BoardingEvaluationUsesCanonicalTransportRules()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        MobileEntity transporter = UnitFactory.Create(
            UnitDefinitionCatalog.Get(130),
            AiTestScenario.CellPosition(8, 8),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0);
        Infantry passenger = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            7,
            8,
            1);
        Infantry foreign = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            9,
            8,
            2);
        state.Map.AddEntity(transporter);
        AiTransportQueries queries = AiTestScenario.CreateWorldView(state, 1).Transport;

        Assert.Equal(
            AiTransportBoardingStatus.CanBoard,
            queries.EvaluateBoarding(passenger.Id, transporter.Id));
        Assert.Equal(
            AiTransportBoardingStatus.PassengerUnavailable,
            queries.EvaluateBoarding(foreign.Id, transporter.Id));
        Assert.Equal(
            AiTransportBoardingStatus.TransporterUnavailable,
            queries.EvaluateBoarding(passenger.Id, Guid.NewGuid()));
        Assert.Null(queries.GetState(passenger.Id));
    }
}
