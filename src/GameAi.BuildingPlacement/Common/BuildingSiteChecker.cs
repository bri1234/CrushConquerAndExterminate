/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Map.Analysis;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Common;

/// <summary>Answers the site questions shared by the headquarters selection and the trial layout.</summary>
/// <remarks>
/// Legality is always decided by the game's own planning query; this class only caches its answers,
/// because the candidate search asks for the same anchors many times.
/// </remarks>
public sealed class BuildingSiteChecker
{
    private readonly AiSpatialQueries _spatial;
    private readonly RegionMap _regionMap;
    private readonly int _spacingInTiles;
    private readonly int[] _chokepointDistances;
    private readonly Dictionary<(int DefinitionId, Point Anchor), bool> _plannable = [];
    private readonly IReadOnlyDictionary<int, Point> _existingBuildings;
    private readonly Dictionary<(int DefinitionId, Point Anchor), (int RegionId, int ChokepointDistance)> _regionSites = [];

    /// <summary>Creates a checker for one decision.</summary>
    /// <param name="spatial">The spatial queries valid for the current decision.</param>
    /// <param name="regionMap">The analyzed terrain regions.</param>
    /// <param name="spacingInTiles">The free tiles kept between planned buildings.</param>
    /// <param name="maximumChokepointClearanceInTiles">The largest chokepoint clearance that will be checked.</param>
    /// <param name="existingBuildings">Living owned buildings adopted into this camp, keyed by role.</param>
    public BuildingSiteChecker(
        AiSpatialQueries spatial,
        RegionMap regionMap,
        int spacingInTiles,
        int maximumChokepointClearanceInTiles,
        IReadOnlyDictionary<int, Point>? existingBuildings = null)
    {
        ArgumentNullException.ThrowIfNull(spatial);
        ArgumentNullException.ThrowIfNull(regionMap);
        ArgumentOutOfRangeException.ThrowIfNegative(spacingInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumChokepointClearanceInTiles);
        _spatial = spatial;
        _existingBuildings = existingBuildings ?? new Dictionary<int, Point>();
        _regionMap = regionMap;
        _spacingInTiles = spacingInTiles;
        _chokepointDistances = CalculateChokepointDistances(regionMap, maximumChokepointClearanceInTiles);
    }

    /// <summary>Gets the complete reserved rectangle of a building.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="anchor">The building anchor tile.</param>
    /// <returns>The reserved rectangle in tile coordinates.</returns>
    public static Rectangle GetBounds(int definitionId, Point anchor) =>
        BuildingDefinitionCatalog.Get(definitionId).Footprint.GetTileBounds(anchor.X, anchor.Y);

    /// <summary>Gets the larger of the horizontal and vertical distance between two tiles.</summary>
    /// <param name="first">The first tile.</param>
    /// <param name="second">The second tile.</param>
    /// <returns>The Chebyshev distance in tiles.</returns>
    public static int GetChebyshevDistance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));

    /// <summary>Gets whether the game permits reserving a building at one anchor.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="anchor">The building anchor tile.</param>
    /// <returns>Whether terrain, bounds, oil sources, and known obstacles permit the building.</returns>
    public bool CanPlan(int definitionId, Point anchor)
    {
        if (_existingBuildings.TryGetValue(definitionId, out Point existing))
        {
            return anchor == existing;
        }

        if (!_plannable.TryGetValue((definitionId, anchor), out bool result))
        {
            BuildingFootprint footprint = BuildingDefinitionCatalog.Get(definitionId).Footprint;
            result = anchor.X >= 0 && anchor.Y >= 0 &&
                _spatial.CanPlanBuilding(definitionId, footprint.GetAnchorPosition(anchor.X, anchor.Y));
            _plannable.Add((definitionId, anchor), result);
        }

        return result;
    }

    /// <summary>Gets whether a camp role already has a living owned building at the exact anchor.</summary>
    public bool IsExisting(int definitionId, Point anchor) =>
        _existingBuildings.TryGetValue(definitionId, out Point existing) && existing == anchor;

    /// <summary>Gets the reserved and the occupied rectangle of a building.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="anchor">The building anchor tile.</param>
    /// <returns>Both rectangles in tile coordinates.</returns>
    public static BuildingArea GetArea(int definitionId, Point anchor)
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(definitionId).Footprint;
        return new BuildingArea(
            footprint.GetTileBounds(anchor.X, anchor.Y),
            footprint.GetOccupiedTileBounds(anchor.X, anchor.Y));
    }

    /// <summary>Gets whether two planned buildings conflict.</summary>
    /// <remarks>
    /// The game forbids overlapping reserved rectangles, but units drive through the reserved cells
    /// a building does not stand on. The spacing is therefore kept between the occupied rectangles.
    /// </remarks>
    /// <param name="first">The first building.</param>
    /// <param name="second">The second building.</param>
    /// <returns>Whether the reserved rectangles overlap or the occupied ones lie too close.</returns>
    public bool AreTooClose(BuildingArea first, BuildingArea second) =>
        first.Reserved.Intersects(second.Reserved) ||
        new Rectangle(
            first.Occupied.Left - _spacingInTiles,
            first.Occupied.Top - _spacingInTiles,
            first.Occupied.Width + 2 * _spacingInTiles,
            first.Occupied.Height + 2 * _spacingInTiles).Intersects(second.Occupied);

    /// <summary>
    /// Gets the region that contains every occupied cell of a building, or zero when a cell leaves
    /// the map, lies outside any region, lies within the clearance of a chokepoint, or the cells span
    /// several regions.
    /// </summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="anchor">The building anchor tile.</param>
    /// <param name="chokepointClearanceInTiles">
    /// The distance an occupied cell must exceed to every chokepoint tile; at most the maximum
    /// clearance of the checker.
    /// </param>
    /// <returns>The positive region identifier or zero.</returns>
    public int GetRegionId(int definitionId, Point anchor, int chokepointClearanceInTiles)
    {
        if (!_regionSites.TryGetValue((definitionId, anchor), out var site))
        {
            site = FindRegionSite(definitionId, anchor);
            _regionSites.Add((definitionId, anchor), site);
        }

        return site.ChokepointDistance > chokepointClearanceInTiles ? site.RegionId : 0;
    }

    /// <summary>Finds a building's region and nearest chokepoint once for all selection passes.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="anchor">The building anchor tile.</param>
    /// <returns>The region and distance, or zeros when the building spans regions or leaves the map.</returns>
    private (int RegionId, int ChokepointDistance) FindRegionSite(int definitionId, Point anchor)
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(definitionId).Footprint;
        Rectangle bounds = footprint.GetTileBounds(anchor.X, anchor.Y);
        if (bounds.Left < 0 || bounds.Top < 0 ||
            bounds.Right > _regionMap.WidthInTiles || bounds.Bottom > _regionMap.HeightInTiles)
        {
            return (0, 0);
        }

        int regionId = 0;
        int distance = int.MaxValue;
        for (int row = bounds.Top; row < bounds.Bottom; row++)
        {
            for (int column = bounds.Left; column < bounds.Right; column++)
            {
                if (!footprint.IsOccupiedCell(column - bounds.Left, row - bounds.Top))
                {
                    continue;
                }

                int tileRegionId = _regionMap.GetRegionId(column, row);
                if (tileRegionId == 0 ||
                    (regionId != 0 && tileRegionId != regionId))
                {
                    return (0, 0);
                }

                regionId = tileRegionId;
                distance = Math.Min(distance, _chokepointDistances[row * _regionMap.WidthInTiles + column]);
            }
        }

        return (regionId, distance);
    }

    /// <summary>Calculates the Chebyshev distance of every tile to the nearest chokepoint tile.</summary>
    /// <param name="regionMap">The analyzed terrain regions.</param>
    /// <param name="maximumDistanceInTiles">The largest distance that has to be exact.</param>
    /// <returns>The row-major distances; tiles beyond the maximum distance hold <see cref="int.MaxValue"/>.</returns>
    private static int[] CalculateChokepointDistances(RegionMap regionMap, int maximumDistanceInTiles)
    {
        var distances = new int[checked(regionMap.WidthInTiles * regionMap.HeightInTiles)];
        Array.Fill(distances, int.MaxValue);
        foreach (Point tile in regionMap.Chokepoints.SelectMany(chokepoint => chokepoint.Tiles))
        {
            for (int row = Math.Max(0, tile.Y - maximumDistanceInTiles);
                 row <= Math.Min(regionMap.HeightInTiles - 1, tile.Y + maximumDistanceInTiles);
                 row++)
            {
                for (int column = Math.Max(0, tile.X - maximumDistanceInTiles);
                     column <= Math.Min(regionMap.WidthInTiles - 1, tile.X + maximumDistanceInTiles);
                     column++)
                {
                    int index = row * regionMap.WidthInTiles + column;
                    distances[index] = Math.Min(
                        distances[index],
                        GetChebyshevDistance(tile, new Point(column, row)));
                }
            }
        }

        return distances;
    }
}

/// <summary>Contains the two rectangles of one planned building.</summary>
/// <param name="Reserved">The complete reserved rectangle that no other building may overlap.</param>
/// <param name="Occupied">The rectangle around the cells the building stands on.</param>
public readonly record struct BuildingArea(Rectangle Reserved, Rectangle Occupied);
