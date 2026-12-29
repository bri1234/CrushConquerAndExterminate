/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameApp.GameScreen;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies read-only arena building inspection independently of graphics and simulation pacing.</summary>
public sealed class TestArenaSelectionTests
{
    private static readonly Rectangle Viewport = new(0, 0, 1024, 768);

    /// <summary>Selects neutral and opposing buildings, including damaged construction sites.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void BuildingsOfEveryOwnerAndConstructionSitesCanBeInspected(int owner)
    {
        var map = new GameMap(32, 32);
        Building building = AddBuilding(map, 75, owner, 160, 160);
        building.EnterState(StructureState.Constructing, Fixed64.FromRaw(Fixed64.OneRaw / 2));
        building.ApplyDamage(10);
        var selection = new TestArenaSelectionController();
        selection.Attach(map, new Dictionary<int, PlayerProductionState>());
        Click(selection, building);
        var status = Assert.IsType<EntitySelectionStatus>(selection.GetStatus());
        Assert.Equal(building.Id, selection.SelectedEntityId);
        Assert.True(status.IsBuilding);
        Assert.Equal(building.HitPoints, status.HitPoints);
        Assert.Equal(building.MaximumHitPoints, status.MaximumHitPoints);
        Assert.Equal(StructureState.Constructing, building.State);
    }

    /// <summary>Uses occupied building tiles under overlapping mobile units and supports neutral bunkers.</summary>
    [Fact]
    public void BuildingFootprintsAndBunkersUseExistingHitTesting()
    {
        var map = new GameMap(32, 32);
        Building building = AddBuilding(map, 72, 1, 160, 160);
        var click = EntitySelectionHitTester.GetPointerBounds(building).Center;
        map.AddEntity(new Aircraft(FixedVector2.FromPixels(click.X, click.Y), 100, 2, 0, 0));
        var bunker = new TechBunker(FixedVector2.FromPixels(640, 320), 0, 252);
        map.AddEntity(bunker);
        var selection = new TestArenaSelectionController();
        selection.Attach(map, new Dictionary<int, PlayerProductionState>());
        Click(selection, building);
        Assert.Equal(building.Id, selection.SelectedEntityId);
        Rectangle bounds = EntitySelectionHitTester.GetWorldBounds(building);
        Rectangle occupied = EntitySelectionHitTester.GetPointerBounds(building);
        Assert.True(occupied.Top > bounds.Top);
        selection.SelectAt(new Point(bounds.Center.X, bounds.Top), Viewport, Viewport, 1);
        Assert.Null(selection.GetStatus());
        Click(selection, bunker);
        Assert.Equal(bunker.Id, selection.SelectedEntityId);
        Assert.True(selection.GetStatus()!.Value.IsBuilding);
        selection.SelectAt(new Point(900, 700), Viewport, Viewport, 1);
        Assert.Null(selection.SelectedEntityId);
    }

    /// <summary>Resolves zoomed clicks relative to the actual visible world and viewport origins.</summary>
    [Theory]
    [InlineData(0.5f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void SelectionFollowsPanZoomAndViewportOffset(float zoom)
    {
        var map = new GameMap(64, 64);
        Building building = AddBuilding(map, 75, 1, 640, 640);
        var selection = new TestArenaSelectionController();
        selection.Attach(map, new Dictionary<int, PlayerProductionState>());
        var viewport = new Rectangle(20, 30, 1024, 768);
        var visible = new Rectangle(512, 512, 1024, 768);
        Point world = EntitySelectionHitTester.GetPointerBounds(building).Center;
        Point screen = viewport.Location + new Point((int)((world.X - visible.X) * zoom), (int)((world.Y - visible.Y) * zoom));
        selection.SelectAt(screen, viewport, visible, zoom);
        Assert.Equal(building.Id, selection.SelectedEntityId);
        selection.SelectAt(new Point(-1, -1), viewport, visible, zoom);
        Assert.Equal(building.Id, selection.SelectedEntityId);
    }

    /// <summary>Inspections do not advance paused upgrades; subsequent simulation steps refresh displayed technology.</summary>
    [Theory]
    [InlineData(75)]
    [InlineData(81)]
    public void InspectionIsReadOnlyAndReflectsCompletedIndividualAndFactionUpgrades(int definitionId)
    {
        var state = LockstepGameState.CreateInitialState(2, 42);
        Building research = AddBuilding(state.Map, 99, 2, 160, 160);
        Building target = AddBuilding(state.Map, definitionId, 2, 320, 320);
        ProductionOrder order = state.Production.StartBuildingUpgrade(Guid.NewGuid(), 2, research.Id, target.Id);
        var selection = new TestArenaSelectionController();
        selection.Attach(state.Map, state.Production.Players);
        ulong before = GameStateHasher.Compute(state);
        Click(selection, target);
        for (int inspection = 0; inspection < 3; inspection++)
        {
            Assert.Equal(0, selection.GetStatus()!.Value.TechnologyLevel);
        }

        Assert.Equal(before, GameStateHasher.Compute(state));
        state.Production.AdvanceTick();
        Assert.True(order.Progress > Fixed64.Zero);
        target.ApplyDamage(10);
        Assert.Equal(target.HitPoints, selection.GetStatus()!.Value.HitPoints);
        for (int tick = 0; state.Production.Orders.Count > 0 && tick < 600; tick++)
        {
            state.Production.AdvanceTick();
        }

        Assert.Empty(state.Production.Orders);
        Assert.Equal(target.Id, selection.SelectedEntityId);
        Assert.Equal(1, selection.GetStatus()!.Value.TechnologyLevel);
    }

    /// <summary>Destroyed, removed, and replaced buildings cannot leave a stale selection behind.</summary>
    [Fact]
    public void DestructionRemovalAndWorldReplacementClearSelection()
    {
        var map = new GameMap(32, 32);
        var players = new Dictionary<int, PlayerProductionState>();
        Building first = AddBuilding(map, 75, 1, 160, 160);
        Building second = AddBuilding(map, 75, 2, 480, 320);
        var selection = new TestArenaSelectionController();
        selection.Attach(map, players);
        Click(selection, first);
        first.ApplyDamage(first.MaximumHitPoints);
        Assert.Null(selection.GetStatus());
        Assert.Null(selection.SelectedEntityId);
        Click(selection, first);
        Assert.Null(selection.SelectedEntityId);
        Click(selection, second);
        map.RemoveEntity(second);
        Assert.Null(selection.GetStatus());
        map.AddEntity(second);
        Click(selection, second);
        selection.Attach(map, players);
        Assert.Null(selection.SelectedEntityId);
        Click(selection, second);
        selection.Attach(new GameMap(32, 32), players);
        Assert.Null(selection.GetStatus());
        selection.Attach(map, players);
        Click(selection, second);
        selection.Reset();
        Assert.Null(selection.GetStatus());
        Assert.Null(selection.SelectedEntityId);
    }

    /// <summary>Clicks the shared pointer footprint using an unscaled camera at the origin.</summary>
    private static void Click(TestArenaSelectionController selection, GameEntity entity) =>
        selection.SelectAt(EntitySelectionHitTester.GetPointerBounds(entity).Center, Viewport, Viewport, 1);

    /// <summary>Adds a real building with the correct definition and sprite identifiers.</summary>
    private static Building AddBuilding(GameMap map, int definitionId, int owner, int x, int y)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(FixedVector2.FromPixels(x, y), definition.MaximumHitPoints,
            owner, definition.Id, definition.SpriteId);
        map.AddEntity(building);
        return building;
    }
}
