/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies prospective tower coverage against actual weapon, terrain, visibility, and building rules.</summary>
public sealed class AiTowerCoverageTests
{
    /// <summary>Range and air-only restrictions apply before the prospective tower exists.</summary>
    [Fact]
    public void GroundCoverageHonorsRangeAndWeaponRole()
    {
        var state = AiTestScenario.CreateState();
        var spatial = AiTestScenario.CreateWorldView(state, 1).CreateSpatialQueries(ignoreFogOfWar: true);
        var origin = AiTestScenario.CellPosition(10, 10);
        Assert.True(spatial.CanTowerCoverGround(112, origin, AiTestScenario.CellPosition(16, 10)));
        Assert.False(spatial.CanTowerCoverGround(112, origin, AiTestScenario.CellPosition(22, 10)));
        Assert.False(spatial.CanTowerCoverGround(109, origin, AiTestScenario.CellPosition(16, 10)));
        Assert.False(spatial.CanTowerCoverGround(99, origin, AiTestScenario.CellPosition(16, 10)));
    }

    /// <summary>A real intervening building blocks the planned tower's shot even though no tower entity exists.</summary>
    [Fact]
    public void BuildingBlocksProspectiveFiringLine()
    {
        var state = AiTestScenario.CreateState();
        AiTestScenario.AddBuilding(state.Map, 99, 1, 14, 10, 1);
        var spatial = AiTestScenario.CreateWorldView(state, 1).CreateSpatialQueries(ignoreFogOfWar: true);
        Assert.False(spatial.CanTowerCoverGround(112, AiTestScenario.CellPosition(10, 10), AiTestScenario.CellPosition(18, 10)));
    }

    /// <summary>Hidden paths give no coverage answer unless full-map placement information was explicitly requested.</summary>
    [Fact]
    public void HiddenFiringLineRequiresExplicitPlacementAccess()
    {
        var state = LockstepGameState.CreateInitialState(2, randomSeed: 42, fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        var world = AiTestScenario.CreateWorldView(state, 1);
        var origin = AiTestScenario.CellPosition(30, 30);
        var target = AiTestScenario.CellPosition(36, 30);
        Assert.False(world.Spatial.CanTowerCoverGround(112, origin, target));
        Assert.True(world.CreateSpatialQueries(ignoreFogOfWar: true).CanTowerCoverGround(112, origin, target));
    }
}
