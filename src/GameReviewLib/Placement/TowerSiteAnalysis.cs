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
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameReviewLib.Placement;

/// <summary>What a tower on one site fires at outside the camp.</summary>
/// <param name="Cells">The enemy positions outside the camp it can engage.</param>
/// <param name="Downhill">The positions among them that it fires at downhill over a cliff.</param>
internal readonly record struct TowerReach(int Cells, int Downhill);

/// <summary>Measures how a tower site uses the terrain: which enemy positions it reaches and which of them downhill.</summary>
/// <remarks>
/// A shot crosses a cliff only towards its low side, so a tower above a cliff fires at units below that cannot fire
/// back. A tower whose shot to an enemy position passes a cliff tile therefore fires downhill.
/// </remarks>
internal static class TowerSiteAnalysis
{
    /// <summary>Measures the reach of a tower at a position.</summary>
    /// <param name="state">The rebuilt state.</param>
    /// <param name="playerId">The tower's owner.</param>
    /// <param name="towerDefinitionId">The tower.</param>
    /// <param name="position">The tower's position.</param>
    /// <param name="enemyCells">The enemy positions outside the camp.</param>
    /// <returns>The positions it engages, and how many of them downhill.</returns>
    internal static TowerReach Measure(PlacementState state, int playerId, int towerDefinitionId, FixedVector2 position,
        IReadOnlyCollection<Point> enemyCells)
    {
        CombatDefinition combat = CombatDefinitionCatalog.Get(towerDefinitionId);
        Point tile = CombatGeometry.ToTile(position);
        int cells = 0;
        int downhill = 0;
        foreach (Point cell in enemyCells)
        {
            FixedVector2 target = FixedVector2.FromPixels(cell.X * MapTile.WidthInPixels, cell.Y * MapTile.HeightInPixels);
            if (state.EvaluateAttack(position, playerId, combat, AttackTarget.OnGround(target)) != AttackReadiness.Ready)
            {
                continue;
            }

            cells++;
            if (LineOfSight.TraceTiles(tile, cell).Any(passed => IsCliff(state.State.Map.Tiles[passed.X, passed.Y].Terrain)))
            {
                downhill++;
            }
        }

        return new TowerReach(cells, downhill);
    }

    /// <summary>Finds the buildable site near a tower that fires downhill at the most enemy positions.</summary>
    /// <param name="state">The rebuilt state without the tower.</param>
    /// <param name="playerId">The tower's owner.</param>
    /// <param name="tower">The tower.</param>
    /// <param name="radiusTiles">How far from the tower's anchor sites are searched.</param>
    /// <param name="enemyCells">The enemy positions outside the camp.</param>
    /// <param name="minimumCells">The positions a site has to engage at least, to cover the same approach.</param>
    /// <returns>The site and its reach, or <see langword="null"/> when no buildable site engages enough positions.</returns>
    internal static (Point Anchor, TowerReach Reach)? FindDownhillSite(PlacementState state, int playerId,
        RecordedStructure tower, int radiusTiles, IReadOnlyCollection<Point> enemyCells, int minimumCells)
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(tower.DefinitionId).Footprint;
        AiSpatialQueries spatial = state.Spatial(playerId);
        (Point Anchor, TowerReach Reach)? best = null;
        for (int row = tower.Tile.Y - radiusTiles; row <= tower.Tile.Y + radiusTiles; row++)
        {
            for (int column = tower.Tile.X - radiusTiles; column <= tower.Tile.X + radiusTiles; column++)
            {
                FixedVector2 position = footprint.GetAnchorPosition(column, row);
                if (column < 0 || row < 0 ||
                    spatial.EvaluateBuildingPlacement(tower.DefinitionId, position) != AiBuildingPlacementStatus.CanPlace)
                {
                    continue;
                }

                TowerReach reach = Measure(state, playerId, tower.DefinitionId, position, enemyCells);
                if (reach.Cells >= minimumCells && reach.Downhill > (best?.Reach.Downhill ?? -1))
                {
                    best = (new Point(column, row), reach);
                }
            }
        }

        return best;
    }

    /// <summary>Gets whether a terrain attribute is a cliff edge.</summary>
    /// <param name="terrain">The terrain.</param>
    /// <returns>Whether shots cross it only towards its low side.</returns>
    private static bool IsCliff(TerrainAttribute terrain) =>
        terrain is >= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast;
}
