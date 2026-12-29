/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies defense updates when the base grows or enemy regions change.</summary>
public sealed class DefenseRefreshTests
{
    /// <summary>Recomputes camp entrances when a new camp building extends the base while the headquarters stays put.</summary>
    [Fact]
    public void ANewCampBuildingRefreshesTheDefensePoints()
    {
        var (state, _) = PrototypeTestScenario.Create();
        PrototypeTestScenario.AddBuilding(state, 84, 1, 19, 19);
        var home = new HomeDefense();
        Update(home, state);
        IReadOnlyList<Point> previous = home.DefensePoints;
        int previousRight = home.Base!.Value.Right;

        PrototypeTestScenario.AddBuilding(state, 75, 1, 31, 12);
        Update(home, state);

        Assert.True(home.Base!.Value.Right > previousRight);
        Assert.NotSame(previous, home.DefensePoints);
        Assert.False(previous.SequenceEqual(home.DefensePoints));
        Assert.Contains(home.GatheringPoint!.Value, home.DefensePoints);
    }

    /// <summary>Keeps the expanded rectangle after the building that extended it disappears.</summary>
    [Fact]
    public void BuildingLossDoesNotShrinkTheBaseRectangle()
    {
        var (state, _) = PrototypeTestScenario.Create();
        PrototypeTestScenario.AddBuilding(state, 84, 1, 19, 19);
        var home = new HomeDefense();
        Update(home, state);
        Building extension = PrototypeTestScenario.AddBuilding(state, 75, 1, 31, 12);
        Update(home, state);
        BaseRectangle expanded = home.Base!.Value;
        Assert.Equal(33, expanded.Right);
        state.Map.RemoveEntity(extension);
        Update(home, state);

        Assert.Equal(expanded, home.Base);
        Assert.True(home.IsInBaseArea(new Point(expanded.Right + HomeDefense.ThreatRadiusInTiles, expanded.Center.Y)));
    }

    /// <summary>Unconditionally includes the area of a replacement headquarters, even far from the previous headquarters.</summary>
    [Fact]
    public void ReplacementHeadquartersExtendsTheRememberedBase()
    {
        var (state, _) = PrototypeTestScenario.Create();
        var home = new HomeDefense();
        Update(home, state);
        BaseRectangle previous = home.Base!.Value;
        state.Map.RemoveEntity(state.Map.Entities.OfType<Building>().Single(building => building.DefinitionId == 72));
        PrototypeTestScenario.AddBuilding(state, 72, 1, 42, 12);
        Update(home, state);

        Assert.True(home.Base!.Value.Contains(previous.Center));
        Assert.True(home.Base!.Value.Contains(new Point(44, 12)));
        Assert.Equal(new Point(42, 12), home.LastHeadquartersAnchor);
    }

    /// <summary>Refreshes the defense points when enemy buildings first become known after initial preparation.</summary>
    [Fact]
    public void FirstEnemyBuildingRefreshesTheDefensePoints()
    {
        var (state, _) = PrototypeTestScenario.Create();
        Building enemy = state.Map.Entities.OfType<Building>().Single(building => building.OwnerId == 2);
        state.Map.RemoveEntity(enemy);
        var home = new HomeDefense();
        Update(home, state);
        IReadOnlyList<Point> previous = home.DefensePoints;
        Assert.Equal(0, home.EnemyReachMask);

        state.Map.AddEntity(enemy);
        Update(home, state);
        Assert.NotSame(previous, home.DefensePoints);
        Assert.Equal(RegionGraph.AllMovementMask, home.EnemyReachMask);
    }

    /// <summary>Refreshes when an enemy obtains a building in a different region, even though the own camp is unchanged.</summary>
    [Fact]
    public void AnotherEnemyBuildingRegionRefreshesTheDefensePoints()
    {
        var (state, _) = PrototypeTestScenario.Create();
        for (int row = 32; row <= 35; row++)
        {
            for (int column = 0; column < state.Map.WidthInTiles; column++)
            {
                state.Map.Tiles[column, row].Terrain = TerrainAttribute.DeepWater;
            }
        }

        var home = new HomeDefense();
        Update(home, state);
        IReadOnlyList<Point> previous = home.DefensePoints;
        PrototypeTestScenario.AddBuilding(state, 74, 2, 45, 12);
        Update(home, state);

        Assert.NotSame(previous, home.DefensePoints);
        Assert.Equal(RegionGraph.AllMovementMask, home.EnemyReachMask);
    }

    /// <summary>Reuses the expensive entrance calculation while only research levels and enemy building counts change.</summary>
    [Fact]
    public void UnchangedCampAndEnemyRegionsReuseTheDefensePoints()
    {
        var (state, factory) = PrototypeTestScenario.Create();
        var home = new HomeDefense();
        Update(home, state);
        IReadOnlyList<Point> previous = home.DefensePoints;
        factory.RestoreUpgradeLevel(4);
        PrototypeTestScenario.AddBuilding(state, 80, 2, 45, 45);
        Update(home, state);

        Assert.Same(previous, home.DefensePoints);
    }

    /// <summary>Measures home defense from a fresh omniscient snapshot and its current region graph.</summary>
    /// <param name="home">The remembered defense state.</param>
    /// <param name="state">The authoritative test state.</param>
    private static void Update(HomeDefense home, LockstepGameState state)
    {
        AiWorldView world = PrototypeTestScenario.World(state);
        HeliumRoles roles = HeliumRoles.Resolve(world.Faction);
        AiMapSnapshot snapshot = world.CreateMapSnapshot(ignoreFogOfWar: true);
        AiMapView map = snapshot.MapView;
        RegionMap regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
        RegionGraph graph = RegionGraph.Create(regions, map.GetTerrain);
        var situation = new Situation(world, snapshot, roles, graph);
        home.Update(world, situation, new DamageMemory(), roles, graph);
    }
}
