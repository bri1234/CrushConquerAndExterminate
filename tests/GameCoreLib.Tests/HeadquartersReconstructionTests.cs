/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies validated, paid headquarters reconstruction without a surviving producer.</summary>
public sealed class HeadquartersReconstructionTests
{
    /// <summary>Charges the normal price for every faction, pauses without money, and completes without a producer.</summary>
    /// <param name="faction">The rebuilding faction.</param>
    /// <param name="definitionId">The faction's headquarters definition.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 72)]
    [InlineData(GameSpriteFaction.Ashborn, 73)]
    [InlineData(GameSpriteFaction.Mechanoids, 74)]
    public void ReconstructionPaysAndCompletesWithoutAProducer(GameSpriteFaction faction, int definitionId)
    {
        var map = new GameMap(32, 32);
        var player = new PlayerProductionState(1, faction, 1);
        var production = new ProductionSystem(map, [player]);
        FixedVector2 position = BuildingDefinitionCatalog.Get(definitionId).Footprint.GetAnchorPosition(12, 12);
        Assert.False(new BuildingSystem(map).CanPlace(definitionId, position, player.PlayerId));
        Assert.False(new ProductionAvailabilityService(map).Evaluate(player,
            ProductionDefinitionCatalog.Get(definitionId), producerId: null).CanStart);

        ProductionOrder order = production.StartHeadquartersReconstruction(Guid.NewGuid(), player.PlayerId,
            definitionId, position, Guid.NewGuid());
        StructureEntity site = Assert.Single(map.Entities.OfType<StructureEntity>());
        Assert.Equal(StructureState.Constructing, site.State);
        Assert.Equal(ProductionDefinitionCatalog.Get(definitionId).Cost, order.TotalCost);
        Assert.Equal(order.TargetEntityId, order.ProducerEntityId);

        for (int tick = 0; tick < 300 && player.Resources > 0; tick++)
        {
            production.AdvanceTick();
        }

        Assert.Equal(0, player.Resources);
        long pausedProgress = order.Progress.RawValue;
        for (int tick = 0; tick < 60; tick++)
        {
            production.AdvanceTick();
        }

        Assert.Equal(pausedProgress, order.Progress.RawValue);
        player.AddResources(order.RemainingCost);
        for (int tick = 0; tick < 10_000 && production.Orders.Count > 0; tick++)
        {
            production.AdvanceTick();
        }

        Assert.Empty(production.Orders);
        Assert.Equal(StructureState.Operational, site.State);
        Assert.Equal(0, player.Resources);
    }

    /// <summary>Uses a budgeted deterministic command and prevents a second headquarters while the first is building.</summary>
    [Fact]
    public void CommandStartsConstructionAndRejectsDuplicates()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        FixedVector2 position = AiTestScenario.CellPosition(12, 12);
        var (issuer, accepted) = AiTestScenario.CreateIssuer(state, commandBudget: 1);

        Assert.Equal(AiCommandStatus.Accepted, issuer.RebuildHeadquarters(72, position).Status);
        Assert.Equal(0, issuer.RemainingBudget);
        GameCommand command = Assert.Single(accepted);
        Assert.Equal(GameCommandKind.RebuildHeadquarters, command.Kind);
        state.ApplyTick(1, accepted);

        ProductionOrder order = Assert.Single(state.Production.Orders);
        Assert.Equal(command.CreateProductionOrderId(), order.Id);
        Assert.Equal(command.UnitId, order.TargetEntityId);
        Assert.False(state.IsCommandValid(GameCommand.RebuildHeadquarters(1, 2, 72,
            AiTestScenario.CellPosition(25, 25))));
    }

    /// <summary>Rejects foreign definitions, ordinary buildings, obstructed sites, and existing mobile headquarters.</summary>
    [Fact]
    public void InvalidReconstructionCommandsAreRejected()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        FixedVector2 position = AiTestScenario.CellPosition(12, 12);
        Assert.False(state.IsCommandValid(GameCommand.RebuildHeadquarters(1, 1, 73, position)));
        Assert.False(state.IsCommandValid(GameCommand.RebuildHeadquarters(1, 1, 75, position)));
        Assert.False(state.IsCommandValid(GameCommand.RebuildHeadquarters(1, 1, 999, position)));
        Assert.False(state.IsCommandValid(GameCommand.RebuildHeadquarters(1, 1, 72,
            FixedVector2.FromPixels(-32, -32))));

        StructureEntity obstruction = StructureFactory.Create(BuildingDefinitionCatalog.Get(75), position, 2);
        state.Map.AddEntity(obstruction);
        Assert.False(state.IsCommandValid(GameCommand.RebuildHeadquarters(1, 1, 72, position)));
        state.Map.RemoveEntity(obstruction);

        AiTestScenario.AddVehicle(state.Map, 42, 1, 25, 25, 1);
        Assert.False(state.IsCommandValid(GameCommand.RebuildHeadquarters(1, 1, 72, position)));
    }

    /// <summary>Does not reveal a reconstruction site's occupancy through fog of war.</summary>
    [Fact]
    public void ReconstructionPlacementRespectsTheObservationScope()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        AiWorldView world = AiTestScenario.CreateWorldView(state, 1);
        FixedVector2 position = AiTestScenario.CellPosition(12, 12);

        Assert.Equal(AiBuildingPlacementStatus.Unknown,
            world.Spatial.EvaluateHeadquartersReconstruction(72, position));
        Assert.Equal(AiBuildingPlacementStatus.CanPlace,
            world.CreateSpatialQueries(ignoreFogOfWar: true).EvaluateHeadquartersReconstruction(72, position));
    }

    /// <summary>Retains the self-managed producer through a snapshot and advances both copies identically.</summary>
    [Fact]
    public void ReconstructionSurvivesASnapshotRoundTrip()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        state.Production.StartHeadquartersReconstruction(Guid.NewGuid(), 1, 72,
            AiTestScenario.CellPosition(12, 12), Guid.NewGuid());
        for (int tick = 0; tick < 30; tick++)
        {
            state.Production.AdvanceTick();
        }

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(state));
        for (int tick = 0; tick < 30; tick++)
        {
            state.Production.AdvanceTick();
            restored.Production.AdvanceTick();
        }

        Assert.Equal(Assert.Single(state.Production.Orders).Progress.RawValue,
            Assert.Single(restored.Production.Orders).Progress.RawValue);
        Assert.Equal(state.Production.Players[1].Resources, restored.Production.Players[1].Resources);
    }

    /// <summary>Cancels and refunds reconstruction when its site is destroyed.</summary>
    [Fact]
    public void DestroyedReconstructionSiteCancelsTheOrder()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        int initialResources = state.Production.Players[1].Resources;
        state.Production.StartHeadquartersReconstruction(Guid.NewGuid(), 1, 72,
            AiTestScenario.CellPosition(12, 12), Guid.NewGuid());
        for (int tick = 0; tick < 30; tick++)
        {
            state.Production.AdvanceTick();
        }

        StructureEntity site = Assert.Single(state.Map.Entities.OfType<StructureEntity>());
        site.State = StructureState.Destroying;
        state.Production.AdvanceTick();

        Assert.Empty(state.Production.Orders);
        Assert.Equal(initialResources, state.Production.Players[1].Resources);
    }
}
