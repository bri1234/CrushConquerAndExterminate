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
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Defense;

/// <summary>Finds tower sites on the camp's high ground that fire down over a cliff.</summary>
/// <remarks>
/// <para>
/// A cliff attribute names the direction in which the terrain descends, and the game lets shots cross a cliff only
/// in that direction. A tower on the high side of a cliff therefore fires at the ground below, while units there
/// cannot fire back up. Such a site stands in the camp's region next to a cliff band whose low side is another
/// region that ground vehicles of the camp can reach, so enemies can come there too. Most cliffs around a camp
/// drop into water, which no ground unit reaches. The tanker's reach decides, because the larger reference vehicle
/// of the camp's traffic does not fit onto the narrow ground right below a cliff.
/// </para>
/// <para>
/// A site is rated by the low tiles right behind the nearby cliff bands that the tower covers under the game's
/// range and line-of-sight rules. The best rated sites are taken first, the nearer one to the headquarters on a
/// tie. Like every camp building a site must lie within the construction range of the planned camp, keep its
/// distance, and leave the camp's traffic routes open.
/// </para>
/// </remarks>
public sealed class CliffTowerSiteFinder
{
    /// <summary>The distance from a tower's footprint at which cliff tiles count as overlooked.</summary>
    private const int CliffReachInTiles = 2;

    /// <summary>The fewest covered low tiles that make a site worth a tower.</summary>
    private const int MinimumCoveredTiles = 3;

    /// <summary>The smallest distance between two chosen sites, so that they watch different stretches.</summary>
    private const int MinimumSiteDistanceInTiles = 6;

    /// <summary>The traffic checks one search makes at most.</summary>
    private const int MaximumTrafficChecks = 16;

    /// <summary>The highest-rated cliff positions shown in diagnostics.</summary>
    private const int MaximumDiagnosticRatings = 40;

    /// <summary>The descending direction of every cliff attribute in enum order, starting at CliffSouth.</summary>
    private static readonly Point[] CliffDownhillOffsets =
    [
        new(0, 1),
        new(0, -1),
        new(-1, 0),
        new(1, 0),
        new(-1, -1),
        new(1, -1),
        new(-1, 1),
        new(1, 1),
    ];

    private readonly AiSpatialQueries _spatial;
    private readonly RegionMap _regions;
    private readonly Func<int, int, TerrainAttribute> _getTerrain;
    private readonly AiPathCostMap _groundReach;
    private readonly BuildingSiteChecker _sites;
    private readonly CampLayoutProbe _probe;

    /// <summary>Creates a finder for one decision.</summary>
    /// <param name="spatial">The spatial queries valid for the current decision.</param>
    /// <param name="regionMap">The analyzed terrain regions.</param>
    /// <param name="getTerrain">Returns the terrain at one valid tile.</param>
    /// <param name="buildings">The faction-specific camp buildings.</param>
    /// <param name="trafficReach">The reachable anchors of the camp's reference vehicle.</param>
    /// <param name="tankerReach">The reachable tanker anchors.</param>
    /// <param name="layoutOptions">The options used to validate camp traffic.</param>
    public CliffTowerSiteFinder(
        AiSpatialQueries spatial,
        RegionMap regionMap,
        Func<int, int, TerrainAttribute> getTerrain,
        CampBuildingSet buildings,
        AiPathCostMap trafficReach,
        AiPathCostMap tankerReach,
        HeadquartersSiteOptions layoutOptions)
    {
        ArgumentNullException.ThrowIfNull(spatial);
        ArgumentNullException.ThrowIfNull(regionMap);
        ArgumentNullException.ThrowIfNull(getTerrain);
        ArgumentNullException.ThrowIfNull(buildings);
        ArgumentNullException.ThrowIfNull(trafficReach);
        ArgumentNullException.ThrowIfNull(tankerReach);
        ArgumentNullException.ThrowIfNull(layoutOptions);
        layoutOptions.Validate();
        _spatial = spatial;
        _regions = regionMap;
        _getTerrain = getTerrain;
        _groundReach = tankerReach;
        _sites = new BuildingSiteChecker(spatial, regionMap, layoutOptions.BuildingSpacingInTiles,
            maximumChokepointClearanceInTiles: 0);
        _probe = new CampLayoutProbe(_sites, regionMap, tankerReach, trafficReach, getTerrain, buildings, layoutOptions);
    }

    /// <summary>Finds the best cliff sites for towers of one definition.</summary>
    /// <param name="towerDefinitionId">The tower definition to place.</param>
    /// <param name="campLayout">The planned camp: headquarters, power station and extractor first.</param>
    /// <param name="obstacles">Further planned buildings, such as the towers at the entrances.</param>
    /// <param name="requiredExitAnchors">Camp exits that must remain reachable.</param>
    /// <param name="maximumSites">The number of sites wanted.</param>
    /// <param name="diagnostics">Optional ratings captured during the search.</param>
    /// <returns>At most the wanted number of sites, best first.</returns>
    public IReadOnlyList<Point> Find(
        int towerDefinitionId,
        IReadOnlyList<CampLayoutBuilding> campLayout,
        IReadOnlyList<CampLayoutBuilding> obstacles,
        IReadOnlyList<Point> requiredExitAnchors,
        int maximumSites,
        TowerSiteDiagnostics? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(campLayout);
        ArgumentNullException.ThrowIfNull(obstacles);
        ArgumentNullException.ThrowIfNull(requiredExitAnchors);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumSites);
        if (campLayout.Count == 0 || maximumSites == 0)
        {
            return [];
        }

        Point headquarters = campLayout[0].Anchor;
        int region = _regions.GetRegionId(headquarters.X, headquarters.Y);
        if (region == 0)
        {
            return [];
        }

        BuildingArea[] planned = [.. campLayout.Concat(obstacles)
            .Select(building => BuildingSiteChecker.GetArea(building.BuildingDefinitionId, building.Anchor))];
        var chosen = new List<Point>();
        int checks = 0;
        foreach ((Point anchor, int covered) in Rate(
                     towerDefinitionId, campLayout, planned, region, headquarters, diagnostics))
        {
            BuildingArea area = BuildingSiteChecker.GetArea(towerDefinitionId, anchor);
            if (chosen.Any(other => BuildingSiteChecker.GetChebyshevDistance(other, anchor) < MinimumSiteDistanceInTiles))
            {
                diagnostics?.Record(new TowerSiteRating(
                    TowerSiteKind.Cliff, anchor, null, covered, "too close to chosen tower"));
                continue;
            }

            if (checks++ == MaximumTrafficChecks)
            {
                break;
            }

            CampLayoutBuilding[] towers = [.. chosen.Append(anchor).Select(site => new CampLayoutBuilding(towerDefinitionId, site))];
            if (!_probe.ValidateDefenses([.. campLayout, .. towers], region, requiredExitAnchors, obstacles))
            {
                diagnostics?.Record(new TowerSiteRating(
                    TowerSiteKind.Cliff, anchor, null, covered, "camp route blocked"));
                continue;
            }

            chosen.Add(anchor);
            diagnostics?.Record(new TowerSiteRating(
                TowerSiteKind.Cliff, anchor, null, covered, IsSelected: true));
            if (chosen.Count == maximumSites)
            {
                break;
            }
        }

        return chosen;
    }

    /// <summary>Rates every permitted anchor within the planned camp's construction range by the low tiles it covers.</summary>
    /// <param name="towerDefinitionId">The tower definition to place.</param>
    /// <param name="campLayout">The planned camp.</param>
    /// <param name="planned">The areas of the planned camp and the further planned buildings.</param>
    /// <param name="region">The camp's region, the high ground.</param>
    /// <param name="headquarters">The headquarters anchor.</param>
    /// <param name="diagnostics">Optional ratings of the best eligible positions.</param>
    /// <returns>The anchors covering enough low tiles, best first.</returns>
    private IEnumerable<(Point Anchor, int Covered)> Rate(int towerDefinitionId, IReadOnlyList<CampLayoutBuilding> campLayout,
        BuildingArea[] planned, int region, Point headquarters, TowerSiteDiagnostics? diagnostics)
    {
        Rectangle camp = campLayout
            .Select(building => BuildingSiteChecker.GetBounds(building.BuildingDefinitionId, building.Anchor))
            .Aggregate(Rectangle.Union);
        int margin = GameCoreLib.Buildings.BuildingSystem.MaximumPlacementDistanceInTiles + 4;
        var rated = new List<(Point Anchor, int Covered, int Distance)>();
        for (int row = Math.Max(0, camp.Top - margin); row < Math.Min(_regions.HeightInTiles, camp.Bottom + margin); row++)
        {
            for (int column = Math.Max(0, camp.Left - margin); column < Math.Min(_regions.WidthInTiles, camp.Right + margin); column++)
            {
                var anchor = new Point(column, row);
                BuildingArea area = BuildingSiteChecker.GetArea(towerDefinitionId, anchor);
                if (!DefenseTowerSitePlanner.IsWithinPlannedRange(towerDefinitionId, campLayout, area.Reserved) ||
                    planned.Any(other => _sites.AreTooClose(other, area)) ||
                    _sites.GetRegionId(towerDefinitionId, anchor, 0) != region ||
                    !_sites.CanPlan(towerDefinitionId, anchor))
                {
                    continue;
                }

                int covered = CountCoveredLowTiles(towerDefinitionId, anchor, area.Occupied, region);
                if (covered >= MinimumCoveredTiles)
                {
                    rated.Add((anchor, covered, BuildingSiteChecker.GetChebyshevDistance(anchor, headquarters)));
                }
            }
        }

        (Point Anchor, int Covered, int Distance)[] ranked = rated
            .OrderByDescending(site => site.Covered)
            .ThenBy(site => site.Distance)
            .ThenBy(site => site.Anchor.Y)
            .ThenBy(site => site.Anchor.X)
            .ToArray();

        if (diagnostics is not null)
        {
            foreach (var (anchor, covered, _) in ranked.Take(MaximumDiagnosticRatings))
            {
                diagnostics.Record(new TowerSiteRating(TowerSiteKind.Cliff, anchor, null, covered));
            }
        }

        return ranked.Select(site => (site.Anchor, site.Covered));
    }

    /// <summary>Counts the low tiles behind the cliffs near a tower that the tower covers from above.</summary>
    /// <param name="towerDefinitionId">The tower definition.</param>
    /// <param name="anchor">The tower anchor.</param>
    /// <param name="occupied">The rectangle the tower stands on.</param>
    /// <param name="region">The camp's region, the high ground.</param>
    /// <returns>The number of distinct covered tiles.</returns>
    private int CountCoveredLowTiles(int towerDefinitionId, Point anchor, Rectangle occupied, int region)
    {
        var covered = new HashSet<Point>();
        for (int row = occupied.Top - CliffReachInTiles; row < occupied.Bottom + CliffReachInTiles; row++)
        {
            for (int column = occupied.Left - CliffReachInTiles; column < occupied.Right + CliffReachInTiles; column++)
            {
                if (!IsInside(column, row) || occupied.Contains(column, row) || !IsCliff(_getTerrain(column, row)))
                {
                    continue;
                }

                Point downhill = CliffDownhillOffsets[_getTerrain(column, row) - TerrainAttribute.CliffSouth];
                if (Cross(column, row, new Point(-downhill.X, -downhill.Y)) is not { } high ||
                    _regions.GetRegionId(high.X, high.Y) != region ||
                    Cross(column, row, downhill) is not { } low ||
                    _regions.GetRegionId(low.X, low.Y) is var lowRegion && (lowRegion == 0 || lowRegion == region) ||
                    _groundReach.GetCost(low) is null || covered.Contains(low) ||
                    !_spatial.CanTowerCoverGround(towerDefinitionId, AiGeometry.GetPosition(anchor), AiGeometry.GetPosition(low)))
                {
                    continue;
                }

                covered.Add(low);
            }
        }

        return covered.Count;
    }

    /// <summary>Crosses a cliff band from one of its tiles and gets the first tile behind it.</summary>
    /// <param name="column">The column of the cliff tile.</param>
    /// <param name="row">The row of the cliff tile.</param>
    /// <param name="step">The crossing direction.</param>
    /// <returns>The first tile that is no cliff, or null at the map edge.</returns>
    private Point? Cross(int column, int row, Point step)
    {
        while (IsInside(column, row))
        {
            if (!IsCliff(_getTerrain(column, row)))
            {
                return new Point(column, row);
            }

            column += step.X;
            row += step.Y;
        }

        return null;
    }

    /// <summary>Gets whether terrain is a directional cliff edge.</summary>
    /// <param name="terrain">The terrain to classify.</param>
    /// <returns>Whether the terrain is a cliff.</returns>
    private static bool IsCliff(TerrainAttribute terrain) =>
        terrain is >= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast;

    /// <summary>Gets whether a tile lies on the map.</summary>
    /// <param name="column">The column.</param>
    /// <param name="row">The row.</param>
    /// <returns>Whether the tile is inside the map.</returns>
    private bool IsInside(int column, int row) =>
        (uint)column < (uint)_regions.WidthInTiles && (uint)row < (uint)_regions.HeightInTiles;
}
