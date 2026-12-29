/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Globalization;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Defense;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.TerrainAnalysis;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>Adapts the headquarters site selection of <c>GameAi.BuildingPlacement</c> to the placement debug overlay.</summary>
/// <remarks>
/// The runner first publishes the region map and then lets the site selector decide inside a headless
/// match of the displayed level, so the overlay shows what a computer player at the selected start
/// would choose.
/// </remarks>
internal static class HeadquartersSiteDebugRunner
{
    private const int DebugRandomSeed = 0x48515354;
    private const int PlanningPlayerId = 1;
    private const int MaximumCandidateLabels = 5;
    private const int CandidateLabelSpacingInTiles = 4;
    // Keeps the building sprites recognizable above their tinted footprints.
    private const float LayoutFootprintStrength = 0.4f;

    /// <summary>Publishes the region map, the rated candidates, and the selected site.</summary>
    /// <param name="level">The level whose start is planned.</param>
    /// <param name="startPosition">The selected start position.</param>
    /// <param name="faction">The selected faction.</param>
    /// <param name="trace">Receives the completed steps.</param>
    /// <param name="cancellationToken">Requests cooperative cancellation.</param>
    internal static void Run(
        GameLevel level,
        StartPosition startPosition,
        GameSpriteFaction faction,
        Action<PlacementPlannerDebugStep> trace,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(trace);
        RegionMapDebugRunner.Run(level, startPosition, faction, trace, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        int startIndex = FindStartIndex(level, startPosition);
        if (startIndex < 0 || level.StartPositions.Count < 2)
        {
            trace(new PlacementPlannerDebugStep(
                PlacementPlannerDebugLayer.Camp,
                "Headquarters site",
                "The site selection needs the selected start and a second start position."));
            return;
        }

        Point startTile = AiGeometry.GetTile(FixedVector2.FromPixels(startPosition.PosX, startPosition.PosY));
        SiteSelectionPlayer player = Select(level, startIndex, faction, startTile);
        HeadquartersSiteSelection selection = player.Selection!;
        cancellationToken.ThrowIfCancellationRequested();
        trace(CreateCandidateStep(selection));
        trace(CreateSiteStep(selection, startTile));
        trace(TowerSiteDebugRunner.CreateStep(
            selection.Selected, player.TowerSites, player.TowerDiagnostics,
            CampBuildingSet.Resolve(faction).LongRangeTowerDefinitionId));
    }

    /// <summary>Gets the index of the selected start position in the level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="startPosition">The selected start position.</param>
    /// <returns>The zero-based index, or -1 when the level does not contain it.</returns>
    private static int FindStartIndex(GameLevel level, StartPosition startPosition)
    {
        for (int index = 0; index < level.StartPositions.Count; index++)
        {
            if (level.StartPositions[index].PosX == startPosition.PosX &&
                level.StartPositions[index].PosY == startPosition.PosY)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Runs the site selection for one start inside a fresh headless match.</summary>
    /// <param name="level">The level to plan on.</param>
    /// <param name="startIndex">The zero-based start position of the planning player.</param>
    /// <param name="faction">The planning player's faction.</param>
    /// <param name="startTile">The planning player's start tile.</param>
    /// <returns>The player holding the site and tower evaluations.</returns>
    private static SiteSelectionPlayer Select(
        GameLevel level,
        int startIndex,
        GameSpriteFaction faction,
        Point startTile)
    {
        var setup = new HeadlessMatchSetup(
            level,
            [
                new HeadlessPlayerSetup(PlanningPlayerId, faction, teamId: 1),
                new HeadlessPlayerSetup(PlanningPlayerId + 1, GameSpriteFaction.Mechanoids, teamId: 2),
            ])
        {
            StartPositionIndices = new Dictionary<int, int>
            {
                [PlanningPlayerId] = startIndex,
                [PlanningPlayerId + 1] = startIndex == 0 ? 1 : 0,
            },
            RandomSeed = DebugRandomSeed,
        };
        HeadlessMatch match = HeadlessMatch.Create(setup);
        var player = new SiteSelectionPlayer(startTile);
        var failures = new List<PlayerAiFailure>();
        new AiDirector([player], failures.Add).Prepare(match.State);
        if (failures.Count > 0)
        {
            throw new InvalidOperationException(failures[0].Exception.Message, failures[0].Exception);
        }

        _ = player.Selection ??
            throw new InvalidOperationException("The site selector produced no headquarters site selection.");
        return player;
    }

    /// <summary>Creates the step showing every rated candidate and every rejected site.</summary>
    /// <param name="selection">The planner's selection.</param>
    /// <returns>The overlay step.</returns>
    private static PlacementPlannerDebugStep CreateCandidateStep(HeadquartersSiteSelection selection)
    {
        var markers = new List<PlacementPlannerDebugMarker>();
        markers.AddRange(selection.Rejections.Select(rejection => new PlacementPlannerDebugMarker(
            PlacementPlannerDebugStyle.Error,
            rejection.HeadquartersAnchor,
            Radius: 5)));
        markers.AddRange(selection.Candidates.Select(candidate => new PlacementPlannerDebugMarker(
            PlacementPlannerDebugStyle.Candidate,
            candidate.HeadquartersAnchor,
            Radius: 5)));

        var labels = new List<PlacementPlannerDebugLabel>();
        for (int index = 0;
             index < selection.Candidates.Count && labels.Count < MaximumCandidateLabels;
             index++)
        {
            HeadquartersSite candidate = selection.Candidates[index];
            if (labels.Any(label => GetChebyshevDistance(label.Tile, candidate.HeadquartersAnchor) <
                    CandidateLabelSpacingInTiles))
            {
                continue;
            }

            labels.Add(new PlacementPlannerDebugLabel(
                candidate.HeadquartersAnchor,
                string.Create(CultureInfo.InvariantCulture, $"#{index + 1}  {candidate.Rating.Total:0.00}")));
        }

        foreach (IGrouping<CampLayoutFailure, HeadquartersSiteRejection> group in selection.Rejections
                     .GroupBy(rejection => rejection.Failure))
        {
            HeadquartersSiteRejection first = group.First();
            labels.Add(new PlacementPlannerDebugLabel(
                first.HeadquartersAnchor,
                string.Create(CultureInfo.InvariantCulture, $"{FormatFailure(first)}  X{group.Count()}")));
        }

        string message = string.Create(
            CultureInfo.InvariantCulture,
            $"Variants: {selection.Candidates.Count} | Failed probes: {selection.Rejections.Count} | " +
            $"Layout probes (all passes): {selection.LayoutProbeCount} | Pair checks: {selection.PairCheckCount}");
        if (selection.UsedFallbackLimits)
        {
            message += " | Fallback limits";
        }

        if (selection.SearchWasTruncated)
        {
            message += " | Search limits omitted alternatives";
        }

        return new PlacementPlannerDebugStep(
            PlacementPlannerDebugLayer.CampSites,
            "Headquarters candidates",
            message,
            markers: markers,
            labels: labels);
    }

    /// <summary>Creates the step showing the selected site and its trial layout as buildings.</summary>
    /// <param name="selection">The planner's selection.</param>
    /// <param name="startTile">The planning player's start tile.</param>
    /// <returns>The overlay step.</returns>
    private static PlacementPlannerDebugStep CreateSiteStep(
        HeadquartersSiteSelection selection,
        Point startTile)
    {
        var startMarker = new PlacementPlannerDebugMarker(PlacementPlannerDebugStyle.Focus, startTile, Radius: 6);
        if (selection.Selected is not HeadquartersSite site)
        {
            string reason = selection.Rejections.Count == 0
                ? "no eligible headquarters and oil-supply pair"
                : FormatFailure(selection.Rejections
                        .GroupBy(rejection => rejection.Failure)
                        .OrderByDescending(group => group.Count())
                        .ThenBy(group => group.Key)
                        .First()
                        .First())
                    .ToLowerInvariant();
            return new PlacementPlannerDebugStep(
                PlacementPlannerDebugLayer.Camp,
                "Headquarters site",
                $"No layout found{(selection.SearchWasTruncated ? " within the search limits" : string.Empty)}: {reason}",
                markers: [startMarker with { Style = PlacementPlannerDebugStyle.Error }]);
        }

        PlacementPlannerDebugRectangle[] rectangles = site.Layout
            .Select((building, index) => new PlacementPlannerDebugRectangle(
                GetLayoutStyle(index),
                BuildingDefinitionCatalog.Get(building.BuildingDefinitionId)
                    .Footprint.GetTileBounds(building.Anchor.X, building.Anchor.Y),
                Layer: 2,
                Strength: LayoutFootprintStrength))
            .ToArray();
        PlacementPlannerDebugBuilding[] buildings = site.Layout
            .Select(building => new PlacementPlannerDebugBuilding(
                building.BuildingDefinitionId,
                building.Anchor))
            .ToArray();
        PlacementPlannerDebugPath[] paths =
        [
            new(PlacementPlannerDebugStyle.Approach, [startTile, site.HeadquartersAnchor]),
            new(PlacementPlannerDebugStyle.Route, [site.OilExtractorAnchor, site.PowerStationAnchor]),
        ];
        HeadquartersSiteRating rating = site.Rating;
        PlacementPlannerDebugLabel[] labels =
        [
            new(
                site.HeadquartersAnchor,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"HQ  RATING {rating.Total:0.00}\n" +
                    $"DEFENSE {rating.DefenseScore:0.00}  TRAVEL {rating.TravelScore:0.00}\n" +
                    $"TANKER {rating.TankerScore:0.00}  RESERVE {rating.ReserveScore:0.00}")),
            new(
                site.PowerStationAnchor,
                string.Create(CultureInfo.InvariantCulture, $"TANKER {site.TankerDistanceInTiles:0.0} TILES")),
        ];
        string message = string.Create(
            CultureInfo.InvariantCulture,
            $"Region {site.RegionId} | Travel {site.TravelDistanceInTiles:0.0} tiles | " +
            $"Tanker {site.TankerDistanceInTiles:0.0} tiles | Rating {rating.Total:0.00}");
        return new PlacementPlannerDebugStep(
            PlacementPlannerDebugLayer.Camp,
            "Headquarters site",
            message,
            rectangles,
            paths,
            [startMarker],
            labels,
            buildings);
    }

    /// <summary>Gets the presentation style of one building of the trial layout.</summary>
    /// <param name="layoutIndex">The index in the layout: headquarters, power station, extractor, others.</param>
    /// <returns>The presentation style.</returns>
    private static PlacementPlannerDebugStyle GetLayoutStyle(int layoutIndex) => layoutIndex switch
    {
        0 => PlacementPlannerDebugStyle.Primary,
        1 => PlacementPlannerDebugStyle.Energy,
        2 => PlacementPlannerDebugStyle.Resource,
        _ => PlacementPlannerDebugStyle.Secondary,
    };

    /// <summary>Formats the reason of a rejected site as an overlay label.</summary>
    /// <param name="rejection">The rejected site.</param>
    /// <returns>The upper-case label text.</returns>
    private static string FormatFailure(HeadquartersSiteRejection rejection) => rejection.Failure switch
    {
        CampLayoutFailure.NoBuildingPosition => $"NO ROOM FOR {rejection.BuildingDefinitionId}",
        CampLayoutFailure.PowerStationEntranceBlocked => "POWER STATION ENTRANCE BLOCKED",
        CampLayoutFailure.TankerRouteBlocked => "TANKER ROUTE BLOCKED",
        CampLayoutFailure.FactoryDoorBlocked => $"DOOR OF {rejection.BuildingDefinitionId} BLOCKED",
        CampLayoutFailure.TankerStopUnreachable => $"TANKER STOP {rejection.BuildingDefinitionId} UNREACHABLE",
        CampLayoutFailure.CampEntranceBlocked => "CAMP ENTRANCE BLOCKED",
        _ => "NO CAMP EXIT",
    };

    /// <summary>Gets the larger of the horizontal and vertical distance between two tiles.</summary>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>The Chebyshev distance in tiles.</returns>
    private static int GetChebyshevDistance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    /// <summary>Selects the headquarters site once from the prepared match, as a computer player would.</summary>
    /// <param name="startTile">The planning origin.</param>
    private sealed class SiteSelectionPlayer(Point startTile) : IPlayerAi
    {
        /// <summary>Gets the selection made in <see cref="Prepare"/>.</summary>
        public HeadquartersSiteSelection? Selection
        {
            get; private set;
        }

        /// <summary>Gets the tower sites chosen around the selected headquarters site.</summary>
        public IReadOnlyList<TowerSite> TowerSites { get; private set; } = [];

        /// <summary>Gets the scored tower positions from the same planning run.</summary>
        public TowerSiteDiagnostics TowerDiagnostics { get; } = new();

        /// <inheritdoc/>
        public int PlayerId => PlanningPlayerId;

        /// <inheritdoc/>
        public AiSkillProfile Profile { get; } = AiSkillProfile.FromSkill(MultiplayerAiSkill.Normal);

        /// <inheritdoc/>
        public void Prepare(AiWorldView world)
        {
            var map = PlacementMapSnapshot.Create(world, ignoreFogOfWar: true);
            var regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
            var buildings = CampBuildingSet.Resolve(world.Faction);
            var spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
            Selection = new HeadquartersSiteSelector(
                spatial,
                map.GetTerrain,
                regions,
                TerrainRegionEvaluator.Evaluate(regions),
                map.OilPatches,
                buildings,
                spatial.FindPathCosts(buildings.MobileHeadquartersDefinitionId, startTile, int.MaxValue),
                HeadquartersSiteOptions.Default,
                AiSeed.Create(DebugRandomSeed, PlanningPlayerId),
                enemyUnits: world.VisibleEnemyUnitObservations,
                enemyStructures: world.VisibleEnemyStructureObservations)
                .Select();

            if (Selection.Selected is HeadquartersSite site)
            {
                TowerSites = TowerSitePlan.Create(
                    world, buildings, site, regions, buildings.LongRangeTowerDefinitionId,
                    TowerDiagnostics);
            }
        }

        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands)
        {
        }
    }
}
