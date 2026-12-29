/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Defense;

/// <summary>Finds traffic-safe defense-tower sites around one camp entrance.</summary>
public sealed class DefenseTowerSitePlanner
{
    /// <summary>The nearest rejected anchors retained for each entrance flank in diagnostics.</summary>
    private const int MaximumRejectedAnchorsPerFlank = 4;

    private readonly AiSpatialQueries _spatial;
    private readonly RegionMap _regions;
    private readonly CampBuildingSet _buildings;
    private readonly DefenseTowerSiteOptions _options;
    private readonly BuildingSiteChecker _sites;
    private readonly CampLayoutProbe _probe;

    /// <summary>Creates a bounded defense-tower site planner for one decision.</summary>
    /// <param name="spatial">The spatial queries valid for the current decision.</param>
    /// <param name="regionMap">The analyzed terrain regions.</param>
    /// <param name="getTerrain">Returns the terrain at one valid tile.</param>
    /// <param name="buildings">The faction-specific camp buildings.</param>
    /// <param name="trafficReach">The reachable anchors of the camp's reference vehicle.</param>
    /// <param name="tankerReach">The reachable tanker anchors.</param>
    /// <param name="layoutOptions">The options used to validate camp traffic.</param>
    /// <param name="options">The bounded tower-site options.</param>
    public DefenseTowerSitePlanner(
        AiSpatialQueries spatial,
        RegionMap regionMap,
        Func<int, int, TerrainAttribute> getTerrain,
        CampBuildingSet buildings,
        AiPathCostMap trafficReach,
        AiPathCostMap tankerReach,
        HeadquartersSiteOptions layoutOptions,
        DefenseTowerSiteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(spatial);
        ArgumentNullException.ThrowIfNull(regionMap);
        ArgumentNullException.ThrowIfNull(getTerrain);
        ArgumentNullException.ThrowIfNull(buildings);
        ArgumentNullException.ThrowIfNull(trafficReach);
        ArgumentNullException.ThrowIfNull(tankerReach);
        ArgumentNullException.ThrowIfNull(layoutOptions);
        _options = options ?? DefenseTowerSiteOptions.Default;
        _options.Validate();
        layoutOptions.Validate();
        _spatial = spatial;
        _regions = regionMap;
        _buildings = buildings;
        _sites = new BuildingSiteChecker(spatial, regionMap, spacingInTiles: 1,
            maximumChokepointClearanceInTiles: 0);
        _probe = new CampLayoutProbe(_sites, regionMap, tankerReach, trafficReach, getTerrain,
            buildings, layoutOptions);
    }

    /// <summary>Returns valid pairs followed by optional single-tower alternatives.</summary>
    /// <param name="request">The bot-independent placement state.</param>
    /// <param name="maximumCandidates">
    /// The number of candidates after which the search stops; every candidate costs a traffic check.
    /// </param>
    /// <param name="diagnostics">Optional ratings captured while evaluating candidates.</param>
    /// <returns>Candidates in deterministic preference order.</returns>
    public IReadOnlyList<DefenseTowerSiteCandidate> FindCandidates(DefenseTowerSiteRequest request,
        int maximumCandidates = int.MaxValue, TowerSiteDiagnostics? diagnostics = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCandidates);
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);
        CampLayoutBuilding[] headquarters = request.CampLayout
            .Where(building => building.BuildingDefinitionId == _buildings.HeadquartersDefinitionId)
            .Take(2)
            .ToArray();
        if (headquarters.Length != 1)
        {
            return [];
        }

        int region = _regions.GetRegionId(headquarters[0].Anchor.X, headquarters[0].Anchor.Y);
        if (region == 0)
        {
            return [];
        }

        CampLayoutBuilding[] retained = [.. request.CampLayout, .. request.Obstacles];
        Point[] left = FindAnchors(request, side: -1, request.FixedLeftAnchor, retained, diagnostics);
        Point[] right = FindAnchors(request, side: 1, request.FixedRightAnchor, retained, diagnostics);
        var candidates = new List<DefenseTowerSiteCandidate>();
        var pairs = from leftAnchor in left
                    from rightAnchor in right
                    orderby Score(leftAnchor, request.Entrance) + Score(rightAnchor, request.Entrance),
                        leftAnchor.Y, leftAnchor.X, rightAnchor.Y, rightAnchor.X
                    select (Left: leftAnchor, Right: rightAnchor);
        foreach ((Point leftAnchor, Point rightAnchor) in pairs)
        {
            if (candidates.Count == maximumCandidates)
            {
                return candidates;
            }

            float score = Score(leftAnchor, request.Entrance) + Score(rightAnchor, request.Entrance);
            if (_sites.AreTooClose(
                    BuildingSiteChecker.GetArea(request.TowerDefinitionId, leftAnchor),
                    BuildingSiteChecker.GetArea(request.TowerDefinitionId, rightAnchor)))
            {
                diagnostics?.Record(new TowerSiteRating(
                    TowerSiteKind.Entrance, leftAnchor, rightAnchor, score, "towers too close",
                    EntranceId: request.Entrance.Id));
                continue;
            }

            if (!Validate(request, region, leftAnchor, rightAnchor))
            {
                diagnostics?.Record(new TowerSiteRating(
                    TowerSiteKind.Entrance, leftAnchor, rightAnchor, score, "camp route blocked",
                    EntranceId: request.Entrance.Id));
                continue;
            }

            candidates.Add(new DefenseTowerSiteCandidate(leftAnchor, rightAnchor, score));
            diagnostics?.Record(new TowerSiteRating(
                TowerSiteKind.Entrance, leftAnchor, rightAnchor, score, EntranceId: request.Entrance.Id));
        }

        if (request.AllowSingleTower)
        {
            foreach (Point anchor in left.Concat(right)
                         .Distinct()
                         .OrderBy(anchor => Score(anchor, request.Entrance))
                         .ThenBy(anchor => anchor.Y)
                         .ThenBy(anchor => anchor.X))
            {
                if (candidates.Count == maximumCandidates)
                {
                    break;
                }

                float score = Score(anchor, request.Entrance);
                if (Validate(request, region, anchor, null))
                {
                    candidates.Add(new DefenseTowerSiteCandidate(anchor, null, score));
                    diagnostics?.Record(new TowerSiteRating(
                        TowerSiteKind.Entrance, anchor, null, score, EntranceId: request.Entrance.Id));
                }
                else
                {
                    diagnostics?.Record(new TowerSiteRating(
                        TowerSiteKind.Entrance, anchor, null, score, "camp route blocked",
                        EntranceId: request.Entrance.Id));
                }
            }
        }

        return candidates;
    }

    /// <summary>Validates required request collections.</summary>
    private static void ValidateRequest(DefenseTowerSiteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.Entrance);
        ArgumentNullException.ThrowIfNull(request.CampLayout);
        ArgumentNullException.ThrowIfNull(request.Obstacles);
        ArgumentNullException.ThrowIfNull(request.ReservedAreas);
        ArgumentNullException.ThrowIfNull(request.ExistingTowerAnchors);
        ArgumentNullException.ThrowIfNull(request.RequiredExitAnchors);
    }

    /// <summary>Returns a bounded set of legal positions wholly on one side of the passage.</summary>
    /// <param name="request">The placement request.</param>
    /// <param name="side">The flank direction.</param>
    /// <param name="fixedAnchor">The required anchor, when one is retained.</param>
    /// <param name="retained">The buildings whose space is reserved.</param>
    /// <param name="diagnostics">Optional ratings of nearby rejected positions.</param>
    /// <returns>The best eligible anchors on this flank.</returns>
    private Point[] FindAnchors(
        DefenseTowerSiteRequest request,
        int side,
        Point? fixedAnchor,
        IReadOnlyList<CampLayoutBuilding> retained,
        TowerSiteDiagnostics? diagnostics)
    {
        if (fixedAnchor is Point required)
        {
            return [required];
        }

        CampEntrance entrance = request.Entrance;
        var candidates = new List<Point>();
        var rejected = new List<TowerSiteRating>();
        for (int row = entrance.Center.Y - _options.SearchRadiusInTiles;
             row <= entrance.Center.Y + _options.SearchRadiusInTiles;
             row++)
        {
            for (int column = entrance.Center.X - _options.SearchRadiusInTiles;
                 column <= entrance.Center.X + _options.SearchRadiusInTiles;
                 column++)
            {
                var anchor = new Point(column, row);
                BuildingArea area = BuildingSiteChecker.GetArea(request.TowerDefinitionId, anchor);
                string? reason = GetAnchorRejectionReason(request, side, retained, anchor, area);
                if (reason is not null)
                {
                    if (diagnostics is not null)
                    {
                        rejected.Add(new TowerSiteRating(
                            TowerSiteKind.Entrance, anchor, null, Score(anchor, entrance), reason,
                            EntranceId: entrance.Id));
                    }

                    continue;
                }

                candidates.Add(anchor);
            }
        }

        if (diagnostics is not null)
        {
            foreach (TowerSiteRating rating in rejected
                         .OrderBy(rating => rating.Score)
                         .Take(MaximumRejectedAnchorsPerFlank))
            {
                diagnostics.Record(rating);
            }
        }

        return candidates
            .OrderBy(anchor => Score(anchor, entrance))
            .ThenBy(anchor => anchor.Y)
            .ThenBy(anchor => anchor.X)
            .Take(_options.MaximumCandidatesPerFlank)
            .ToArray();
    }

    /// <summary>Reports the first failed entrance-flank check for one tower anchor.</summary>
    /// <param name="request">The placement request.</param>
    /// <param name="side">The entrance flank being searched.</param>
    /// <param name="retained">The buildings whose space is already reserved.</param>
    /// <param name="anchor">The candidate anchor.</param>
    /// <param name="area">The candidate's placement area.</param>
    /// <returns>A short rejection reason, or null when the anchor passes the initial checks.</returns>
    private string? GetAnchorRejectionReason(
        DefenseTowerSiteRequest request,
        int side,
        IReadOnlyList<CampLayoutBuilding> retained,
        Point anchor,
        BuildingArea area)
    {
        CampEntrance entrance = request.Entrance;
        Vector2[] corners =
        [
            new(area.Reserved.Left, area.Reserved.Top),
            new(area.Reserved.Right, area.Reserved.Top),
            new(area.Reserved.Left, area.Reserved.Bottom),
            new(area.Reserved.Right, area.Reserved.Bottom),
        ];
        if (corners.Any(corner => side * Vector2.Dot(
                corner - entrance.Center.ToVector2(), entrance.Across) < _options.MinimumFlankDistance) ||
            Vector2.Dot(area.Reserved.Center.ToVector2() - entrance.Center.ToVector2(), entrance.Outward) >
                _options.MaximumOutwardDistanceInTiles)
        {
            return "outside entrance flank";
        }

        if (entrance.Passage.Any(tile => PassageBounds(tile).Intersects(area.Reserved)))
        {
            return "passage blocked";
        }

        if (retained.Any(other => _sites.AreTooClose(area,
                BuildingSiteChecker.GetArea(other.BuildingDefinitionId, other.Anchor))) ||
            request.ReservedAreas.Any(reservation => reservation.Intersects(area.Reserved)))
        {
            return "reserved building area";
        }

        if (!request.ExistingTowerAnchors.Contains(anchor))
        {
            if (!_sites.CanPlan(request.TowerDefinitionId, anchor))
            {
                return "building site unavailable";
            }

            if (request.PlanAhead
                ? !IsWithinPlannedRange(request.TowerDefinitionId, request.CampLayout, area.Reserved)
                : _spatial.EvaluateBuildingPlacement(request.TowerDefinitionId, AiGeometry.GetPosition(anchor)) !=
                    AiBuildingPlacementStatus.CanPlace)
            {
                return request.PlanAhead ? "outside construction range" : "cannot build now";
            }
        }

        return _spatial.CanTowerCoverGround(
            request.TowerDefinitionId,
            AiGeometry.GetPosition(anchor),
            AiGeometry.GetPosition(entrance.Center))
            ? null
            : "cannot cover entrance";
    }

    /// <summary>Gets whether a site lies within the construction range of a planned camp building.</summary>
    /// <param name="towerDefinitionId">The tower to place.</param>
    /// <param name="campLayout">The planned camp buildings.</param>
    /// <param name="bounds">The reserved rectangle of the site.</param>
    /// <returns>Whether a camp building that opens range for towers, the oil extractor included, is close enough.</returns>
    internal static bool IsWithinPlannedRange(int towerDefinitionId, IReadOnlyList<CampLayoutBuilding> campLayout,
        Rectangle bounds)
    {
        BuildingDefinition tower = BuildingDefinitionCatalog.Get(towerDefinitionId);
        return campLayout.Any(building =>
            BuildingSystem.ProvidesPlacementRange(tower, BuildingDefinitionCatalog.Get(building.BuildingDefinitionId)) &&
            BuildingSystem.IsWithinPlacementDistance(bounds,
                BuildingSiteChecker.GetBounds(building.BuildingDefinitionId, building.Anchor),
                BuildingSystem.MaximumPlacementDistanceInTiles));
    }

    /// <summary>Checks the full camp traffic network after adding one candidate.</summary>
    private bool Validate(
        DefenseTowerSiteRequest request,
        int region,
        Point leftAnchor,
        Point? rightAnchor)
    {
        var additions = new List<CampLayoutBuilding>
        {
            new(request.TowerDefinitionId, leftAnchor),
        };
        if (rightAnchor is Point right)
        {
            additions.Add(new CampLayoutBuilding(request.TowerDefinitionId, right));
        }

        CampLayoutBuilding[] layout = [.. request.CampLayout, .. additions];
        return _probe.ValidateDefenses(layout, region, request.RequiredExitAnchors, request.Obstacles);
    }

    /// <summary>Returns the clearance rectangle around one passage tile.</summary>
    private Rectangle PassageBounds(Point tile)
    {
        int clearance = _options.PassageClearanceInTiles;
        return new Rectangle(
            tile.X - clearance,
            tile.Y - clearance,
            2 * clearance + 1,
            2 * clearance + 1);
    }

    /// <summary>Scores close flanks near the mouth while preferring the protected camp side.</summary>
    private static float Score(Point anchor, CampEntrance entrance)
    {
        Vector2 offset = anchor.ToVector2() - entrance.Center.ToVector2();
        float outward = Vector2.Dot(offset, entrance.Outward);
        return offset.LengthSquared() + Math.Max(0, outward) * 4;
    }
}
