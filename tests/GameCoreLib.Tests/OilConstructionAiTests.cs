/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies that AI oil placement uses the shared rules without revealing hidden sources.</summary>
public sealed class OilConstructionAiTests
{
    /// <summary>Applies the extractor exception to planning and both authoritative AI placement queries.</summary>
    [Theory]
    [InlineData(103, false)]
    [InlineData(103, true)]
    [InlineData(115, false)]
    [InlineData(115, true)]
    [InlineData(118, false)]
    [InlineData(118, true)]
    public void DefensivePlanningMatchesPlacement(int definitionId, bool hasExtractor)
    {
        LockstepGameState state = AiTestScenario.CreateState();
        OilPatch source = AiTestScenario.AddOilPatch(state.Map, 20, 20, 1);
        AiTestScenario.AddBuilding(state.Map, 75, 1, 28, 19, 2);
        if (hasExtractor)
        {
            Building extractor = AiTestScenario.AddBuilding(state.Map, 87, 1, 20, 20, 3);
            source.Occupy(extractor.Id);
        }

        FixedVector2 position = AiTestScenario.CellPosition(24, 20);
        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, 1).Spatial;
        AiBuildingPlacementStatus expected = hasExtractor
            ? AiBuildingPlacementStatus.CanPlace
            : AiBuildingPlacementStatus.CannotPlace;

        Assert.Equal(hasExtractor, spatial.CanPlanBuilding(definitionId, position));
        Assert.Equal(expected, spatial.EvaluateBuildingPlacement(definitionId, position));
        Assert.Equal(expected, spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(definitionId, position));
        Assert.Equal(hasExtractor, new BuildingSystem(state.Map).CanPlace(definitionId, position, ownerId: 1));
    }

    /// <summary>Rejects planning when only a clear barracks mask row overlaps known oil.</summary>
    [Fact]
    public void PlanningChecksTheCompleteBuildingFootprint()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        AiTestScenario.AddOilPatch(state.Map, 20, 20, 1);
        AiTestScenario.AddBuilding(state.Map, 75, 1, 15, 13, 2);
        FixedVector2 position = AiTestScenario.CellPosition(20, 15);
        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, 1).Spatial;

        Assert.False(spatial.CanPlanBuilding(75, position));
        Assert.Equal(AiBuildingPlacementStatus.CannotPlace, spatial.EvaluateBuildingPlacement(75, position));
        Assert.Equal(AiBuildingPlacementStatus.CannotPlace,
            spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(75, position));
    }

    /// <summary>Uses the planning knowledge filter for the extractor exception as well as oil sources.</summary>
    [Fact]
    public void UnknownExtractorDoesNotGrantThePlanningException()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        AiTestScenario.AddOilPatch(state.Map, 20, 20, 1);
        Building extractor = AiTestScenario.AddBuilding(state.Map, 87, 1, 20, 20, 2);
        var rules = new BuildingPlacementRules(state.Map);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(103);
        FixedVector2 position = AiTestScenario.CellPosition(24, 20);

        Assert.False(rules.CanPlanPlacement(definition, position, 1, entity => entity is OilPatch));
        Assert.True(rules.CanPlanPlacement(definition, position, 1,
            entity => entity is OilPatch || ReferenceEquals(entity, extractor)));
    }

    /// <summary>Defers defensive placement when a source outside the visible footprint could block it.</summary>
    [Theory]
    [InlineData(103)]
    [InlineData(115)]
    [InlineData(118)]
    public void HiddenOilOutsideTheFootprintDoesNotLeakThroughDefenseQueries(int definitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            2, randomSeed: 42, fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        AiTestScenario.AddBuilding(state.Map, 75, 1, 28, 19, 1);
        FixedVector2 position = AiTestScenario.CellPosition(24, 20);
        Rectangle footprint = BuildingDefinitionCatalog.Get(definitionId).Footprint.GetTileBounds(24, 20);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                state.FogOfWar.Players[1].Reveal(column, row);
            }
        }

        AiSpatialQueries before = AiTestScenario.CreateWorldView(state, 1).Spatial;
        Assert.True(before.CanPlanBuilding(definitionId, position));
        Assert.Equal(AiBuildingPlacementStatus.Unknown, before.EvaluateBuildingPlacement(definitionId, position));

        AiTestScenario.AddOilPatch(state.Map, 20, 20, 2);
        AiWorldView world = AiTestScenario.CreateWorldView(state, 1);
        Assert.True(world.Spatial.CanPlanBuilding(definitionId, position));
        Assert.Equal(AiBuildingPlacementStatus.Unknown,
            world.Spatial.EvaluateBuildingPlacement(definitionId, position));
        Assert.Equal(AiBuildingPlacementStatus.Unknown,
            world.Spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(definitionId, position));
        Assert.False(world.CreateSpatialQueries(ignoreFogOfWar: true).CanPlanBuilding(definitionId, position));
    }
}
