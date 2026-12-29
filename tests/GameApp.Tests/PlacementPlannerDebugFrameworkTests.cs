/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameApp.Application;
using GameApp.GameScreen;
using GameApp.Multiplayer;
using GameApp.UI;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies the algorithm-neutral placement-planner debug framework.</summary>
public sealed class PlacementPlannerDebugFrameworkTests
{
    /// <summary>Reports that no planner is installed while retaining the placement arena.</summary>
    [Fact]
    public void MissingPlannerIsReportedAsUnavailable()
    {
        var controller = new PlacementPlannerPlaybackController();

        controller.Attach(CreateLevel(), [PlacementPlannerDebugLayer.Camp]);

        PlacementPlannerPlayback playback = Assert.IsType<PlacementPlannerPlayback>(
            controller.Overlay?.Playback);
        Assert.Equal(PlacementPlannerPlaybackStatus.Unavailable, playback.Status);
        Assert.Equal("Placement planner unavailable.", playback.Message);
    }

    /// <summary>Hides every layer when any is visible and shows all layers otherwise.</summary>
    [Fact]
    public void ToggleAllLayersHidesAndShowsEveryLayer()
    {
        var controller = new PlacementPlannerPlaybackController();
        controller.Attach(CreateLevel(), []);
        Assert.Null(controller.Overlay);

        controller.ToggleAllLayers();
        Assert.Equal(Enum.GetValues<PlacementPlannerDebugLayer>(), controller.VisibleLayers.Order());
        Assert.NotNull(controller.Overlay);

        controller.ToggleLayer(PlacementPlannerDebugLayer.Regions);
        controller.ToggleAllLayers();
        Assert.Empty(controller.VisibleLayers);
        Assert.Null(controller.Overlay);
    }

    /// <summary>Cycles the faction and keeps it and the visible layers when another map is attached.</summary>
    [Fact]
    public void FactionAndLayersSurviveAttachingAnotherLevel()
    {
        var controller = new PlacementPlannerPlaybackController();
        controller.Attach(CreateLevel(), [PlacementPlannerDebugLayer.Camp]);
        controller.SelectStart(1);
        controller.CycleFaction();

        PlacementPlannerDebugOverlay overlay =
            Assert.IsType<PlacementPlannerDebugOverlay>(controller.Overlay);
        Assert.Equal(GameSpriteFaction.Ashborn, overlay.Faction);
        Assert.Equal(2, overlay.Playback.StartPositionNumber);
        Assert.Equal(PlacementPlannerPlaybackStatus.Unavailable, overlay.Playback.Status);

        controller.Attach(CreateLevel(), controller.VisibleLayers);

        overlay = Assert.IsType<PlacementPlannerDebugOverlay>(controller.Overlay);
        Assert.Equal(GameSpriteFaction.Ashborn, overlay.Faction);
        Assert.Equal(1, overlay.Playback.StartPositionNumber);
        Assert.Equal([PlacementPlannerDebugLayer.Camp], controller.VisibleLayers);
    }

    /// <summary>Shows only the received steps of visible layers without planning again.</summary>
    [Fact]
    public void OverlayShowsOnlyStepsOfVisibleLayers()
    {
        int runCount = 0;
        var controller = new PlacementPlannerPlaybackController(
            (_, _, _, trace, _) =>
            {
                Interlocked.Increment(ref runCount);
                trace(new PlacementPlannerDebugStep(PlacementPlannerDebugLayer.Regions, "Regions", "Region step."));
                trace(new PlacementPlannerDebugStep(PlacementPlannerDebugLayer.Camp, "Camp", "Camp step."));
            });
        controller.Attach(
            CreateLevel(),
            [PlacementPlannerDebugLayer.Regions, PlacementPlannerDebugLayer.Camp]);
        bool completed = SpinWait.SpinUntil(() =>
        {
            controller.Update(TimeSpan.Zero);
            return controller.Overlay?.Playback.Status ==
                PlacementPlannerPlaybackStatus.Completed;
        }, TimeSpan.FromSeconds(5));
        Assert.True(completed);
        Assert.Equal(new[] { "Regions", "Camp" }, GetVisibleTitles(controller));

        controller.ToggleLayer(PlacementPlannerDebugLayer.Regions);
        Assert.Equal(new[] { "Camp" }, GetVisibleTitles(controller));

        controller.ToggleLayer(PlacementPlannerDebugLayer.Camp);
        Assert.Null(controller.Overlay);

        controller.ToggleLayer(PlacementPlannerDebugLayer.Regions);
        Assert.Equal(new[] { "Regions" }, GetVisibleTitles(controller));
        Assert.Equal(1, runCount);
        controller.Reset();
    }

    /// <summary>Marks a non-progressing adapter stalled and requests cancellation.</summary>
    [Fact]
    public void WatchdogRetainsStalledState()
    {
        var controller = new PlacementPlannerPlaybackController(
            (_, _, _, _, token) =>
            {
                token.WaitHandle.WaitOne();
                token.ThrowIfCancellationRequested();
            });
        controller.Attach(CreateLevel(), [PlacementPlannerDebugLayer.Camp]);

        controller.Update(TimeSpan.FromSeconds(11));

        Assert.Equal(
            PlacementPlannerPlaybackStatus.Stalled,
            controller.Overlay?.Playback.Status);
        controller.Reset();
    }

    /// <summary>Copies adapter collections so later changes cannot affect a rendered step.</summary>
    [Fact]
    public void DebugStepCopiesPresentationData()
    {
        var rectangles = new List<PlacementPlannerDebugRectangle>
        {
            new(PlacementPlannerDebugStyle.Primary, new Rectangle(1, 2, 3, 4)),
        };
        var paths = new List<PlacementPlannerDebugPath>
        {
            new(PlacementPlannerDebugStyle.Route, [new Point(1, 1), new Point(2, 1)]),
        };
        var markers = new List<PlacementPlannerDebugMarker>
        {
            new(PlacementPlannerDebugStyle.Focus, new Point(3, 3)),
        };
        var labels = new List<PlacementPlannerDebugLabel>
        {
            new(new Point(4, 4), "Label"),
        };
        var buildings = new List<PlacementPlannerDebugBuilding>
        {
            new(72, new Point(5, 5)),
        };

        var step = new PlacementPlannerDebugStep(
            PlacementPlannerDebugLayer.Camp,
            "Snapshot",
            "Copied data.",
            rectangles,
            paths,
            markers,
            labels,
            buildings);
        rectangles.Clear();
        paths.Clear();
        markers.Clear();
        labels.Clear();
        buildings.Clear();

        Assert.Equal(PlacementPlannerDebugLayer.Camp, step.Layer);
        Assert.Single(step.Rectangles);
        Assert.Single(step.Paths);
        Assert.Single(step.Markers);
        Assert.Single(step.Labels);
        Assert.Single(step.Buildings);
    }

    /// <summary>Converts neutral tile rectangles into camera-relative world pixels.</summary>
    [Fact]
    public void GeometryConvertsTileBounds()
    {
        Assert.Equal(
            new Rectangle(288, 304, 128, 96),
            PlacementPlannerDebugGeometry.GetViewBounds(
                new Rectangle(10, 11, 4, 3),
                new Rectangle(32, 48, 640, 480)));
    }

    /// <summary>Carries the neutral overlay through one immutable match frame.</summary>
    [Fact]
    public void MatchFrameCarriesPlacementPlannerOverlay()
    {
        var playback = new PlacementPlannerPlayback(
            1,
            1,
            Point.Zero,
            steps: [],
            PlacementPlannerPlaybackStatus.Unavailable,
            "Placement planner unavailable.");
        var overlay = new PlacementPlannerDebugOverlay(
            GameSpriteFaction.Remnants,
            playback);
        var metrics = new UiMetrics(new Viewport(0, 0, 1280, 720), 1f);
        var view = new MatchFrameView(
            null!,
            null!,
            null!,
            Point.Zero,
            GameCursorMode.Default,
            ShowDebugOverlay: false,
            overlay,
            default,
            PlacementPreview: null,
            SelectedEntityStatuses: [],
            EntitySelectionRectangle: null,
            TargetSelectionFeedback: null,
            AnimationElapsedTime: TimeSpan.Zero,
            MinimapSize.Normal,
            metrics);

        Assert.Same(overlay, view.PlacementPlannerOverlay);
    }

    /// <summary>Publishes regions, chokepoints, connections, and region ratings as one overlay step.</summary>
    [Fact]
    public void RegionRunnerPublishesRegionsAndChokepoints()
    {
        var map = new GameMap(40, 40);
        for (int column = 0; column < map.WidthInTiles; column++)
        {
            if (column is not (19 or 20))
            {
                map.Tiles[column, 20].Terrain = TerrainAttribute.CliffNorth;
            }
        }

        var level = new GameLevel(map);
        PlacementPlannerDebugStep? step = null;

        RegionMapDebugRunner.Run(
            level,
            default,
            GameSpriteFaction.Remnants,
            value => step = value,
            CancellationToken.None);

        PlacementPlannerDebugStep result = Assert.IsType<PlacementPlannerDebugStep>(step);
        Assert.Equal(PlacementPlannerDebugLayer.Regions, result.Layer);
        Assert.Equal("Regions: 2 | Chokepoints: 1", result.Message);
        PlacementPlannerDebugRectangle[] regionRectangles = result.Rectangles
            .Where(rectangle => rectangle.Style == PlacementPlannerDebugStyle.Region)
            .ToArray();
        Assert.Equal(1562, regionRectangles.Sum(rectangle =>
            rectangle.Bounds.Width * rectangle.Bounds.Height));
        Assert.Equal(
            new[] { 0, 1 },
            regionRectangles.Select(rectangle => rectangle.PaletteIndex).Distinct().Order());
        Assert.Equal(
            new[] { new Rectangle(19, 20, 1, 1), new Rectangle(20, 20, 1, 1) },
            result.Rectangles
                .Where(rectangle => rectangle.Style == PlacementPlannerDebugStyle.Exit)
                .Select(rectangle => rectangle.Bounds));
        PlacementPlannerDebugPath connection = Assert.Single(result.Paths);
        Assert.Equal(3, connection.Tiles.Count);
        Assert.Equal(new Point(19, 20), connection.Tiles[1]);
        Assert.Equal(
            new[] { connection.Tiles[0], connection.Tiles[2] }
                .OrderBy(tile => tile.Y)
                .ThenBy(tile => tile.X),
            result.Labels
                .Select(label => label.Tile)
                .OrderBy(tile => tile.Y)
                .ThenBy(tile => tile.X));
        Assert.All(result.Labels, label =>
        {
            Assert.StartsWith("REGION ", label.Text);
            Assert.Contains("  DEFENSE ", label.Text);
            Assert.Contains("\nCLIFF ", label.Text);
        });
    }

    /// <summary>Publishes the region map, headquarters candidates, camp layout, and tower ratings.</summary>
    [Fact]
    public void HeadquartersSiteRunnerPublishesCandidatesAndSelectedLayout()
    {
        var level = new GameLevel(new GameMap(64, 64));
        level.AddStartPosition(new StartPosition
        {
            PosX = 12 * MapTile.WidthInPixels,
            PosY = 32 * MapTile.HeightInPixels,
        });
        level.AddStartPosition(new StartPosition
        {
            PosX = 52 * MapTile.WidthInPixels,
            PosY = 8 * MapTile.HeightInPixels,
        });
        level.Map.AddEntity(new OilPatch(
            FixedVector2.FromPixels(30 * MapTile.WidthInPixels, 32 * MapTile.HeightInPixels),
            ownerId: 0,
            spriteId: 16));
        var steps = new List<PlacementPlannerDebugStep>();

        HeadquartersSiteDebugRunner.Run(
            level,
            level.StartPositions[0],
            GameSpriteFaction.Remnants,
            steps.Add,
            CancellationToken.None);

        Assert.Equal(
            ["Region map", "Headquarters candidates", "Headquarters site", "Tower site preview"],
            steps.Select(step => step.Title));
        Assert.Equal(
            new[]
            {
                PlacementPlannerDebugLayer.Regions,
                PlacementPlannerDebugLayer.CampSites,
                PlacementPlannerDebugLayer.Camp,
                PlacementPlannerDebugLayer.Towers,
            },
            steps.Select(step => step.Layer));
        Assert.Contains(
            steps[1].Markers,
            marker => marker.Style == PlacementPlannerDebugStyle.Candidate);
        PlacementPlannerDebugStep site = steps[2];
        Assert.StartsWith("Region ", site.Message);
        Assert.Equal(
            [
                PlacementPlannerDebugStyle.Primary,
                PlacementPlannerDebugStyle.Energy,
                PlacementPlannerDebugStyle.Resource,
                PlacementPlannerDebugStyle.Secondary,
                PlacementPlannerDebugStyle.Secondary,
                PlacementPlannerDebugStyle.Secondary,
                PlacementPlannerDebugStyle.Secondary,
            ],
            site.Rectangles.Select(rectangle => rectangle.Style));
        Assert.Equal(
            site.Rectangles.Select(rectangle => rectangle.Bounds),
            site.Buildings.Select(building => BuildingDefinitionCatalog.Get(building.DefinitionId)
                .Footprint.GetTileBounds(building.AnchorTile.X, building.AnchorTile.Y)));
        Assert.Contains(site.Labels, label => label.Text.StartsWith("HQ  RATING ", StringComparison.Ordinal));

        PlacementPlannerDebugStep towers = steps[3];
        Assert.Contains("E: lower pair cost per entrance", towers.Message);
        Assert.Contains(towers.Markers, marker => marker.Style == PlacementPlannerDebugStyle.Focus);
        Assert.Contains(towers.Labels, label => label.Text.Contains("SELECTED", StringComparison.Ordinal));
        Assert.Contains(towers.Buildings, building => towers.Markers.Any(marker =>
            marker.Style == PlacementPlannerDebugStyle.Focus && marker.Tile == building.AnchorTile));
    }

    /// <summary>Creates one open level with two selectable start positions.</summary>
    private static GameLevel CreateLevel()
    {
        var level = new GameLevel(new GameMap(48, 48));
        level.AddStartPosition(new StartPosition
        {
            PosX = 20 * MapTile.WidthInPixels,
            PosY = 20 * MapTile.HeightInPixels,
        });
        level.AddStartPosition(new StartPosition
        {
            PosX = 30 * MapTile.WidthInPixels,
            PosY = 30 * MapTile.HeightInPixels,
        });
        return level;
    }

    /// <summary>Gets the titles of the steps the overlay currently shows.</summary>
    private static string[] GetVisibleTitles(PlacementPlannerPlaybackController controller) =>
        Assert.IsType<PlacementPlannerDebugOverlay>(controller.Overlay).Playback.Steps
            .Select(step => step.Title)
            .ToArray();
}
