/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Enums;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks prospective unit firing lines used by defensive placement.</summary>
public sealed class AiUnitCoverageTests
{
    /// <summary>An infantry unit can cover low ground over a descending cliff from above.</summary>
    [Fact]
    public void DescendingCliffAllowsTheHighGroundShot()
    {
        var state = AiTestScenario.CreateState();
        state.Map.Tiles[10, 12].Terrain = TerrainAttribute.CliffSouth;
        AiSpatialQueries spatial = AiTestScenario.CreateWorldView(state, 1)
            .CreateSpatialQueries(ignoreFogOfWar: true);

        Assert.True(spatial.CanUnitCoverGround(AiTestScenario.InfantryDefinitionId, 0,
            AiTestScenario.CellPosition(10, 10), AiTestScenario.CellPosition(10, 14)));
        Assert.False(spatial.CanUnitCoverGround(AiTestScenario.InfantryDefinitionId, 0,
            AiTestScenario.CellPosition(10, 14), AiTestScenario.CellPosition(10, 10)));
    }
}
