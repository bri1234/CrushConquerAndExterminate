/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the search for the closest free building position.</summary>
public sealed class AiBuildingPlacementTests
{
    /// <summary>The small building that is placed within the range of an own building.</summary>
    private const int BuildingDefinitionId = 115;

    /// <summary>The barracks whose construction range the placement uses; walls open no range.</summary>
    private const int RangeSourceDefinitionId = 75;

    /// <summary>
    /// Near the map corner the search rings reach beyond the map. The caller's filter sees only the positions the
    /// game permits, so it may convert them to tiles, and a rejected position gives way to the next closest one.
    /// </summary>
    [Fact]
    public void FilterSeesOnlyLegalPositionsAndSkipsRejectedOnes()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        state.Map.AddEntity(StructureFactory.Create(BuildingDefinitionCatalog.Get(RangeSourceDefinitionId),
            AiTestScenario.CellPosition(1, 1), ownerId: 1));
        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);
        FixedVector2 origin = AiTestScenario.CellPosition(0, 0);
        FixedVector2 closest = Assert.NotNull(
            AiBuildingPlacement.FindFreePosition(world.Spatial, BuildingDefinitionId, origin));

        var seen = new List<Point>();
        FixedVector2? next = AiBuildingPlacement.FindFreePosition(world.Spatial, BuildingDefinitionId, origin,
            isAccepted: position =>
            {
                seen.Add(AiGeometry.GetTile(position));
                return position != closest;
            });

        Assert.NotNull(next);
        Assert.NotEqual(closest, next.Value);
        Assert.Equal(AiGeometry.GetTile(closest), seen[0]);
        Assert.Equal(AiGeometry.GetTile(next.Value), seen[^1]);
    }
}
