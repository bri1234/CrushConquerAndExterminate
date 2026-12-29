/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameAi.BuildingPlacement.Common;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.CampLayout;

/// <summary>Deterministically anchors a starting camp to an existing headquarters and nearby owned buildings.</summary>
public static class ExistingCampBuildings
{
    /// <summary>The radius around the headquarters within which a free traffic origin is searched.</summary>
    private const int OriginRadiusInTiles = 8;

    /// <summary>Chooses the first headquarters in map order and the nearest living structure for each camp role.</summary>
    public static IReadOnlyDictionary<int, Point> Find(
        IReadOnlyList<AiStructureObservation> structures, CampBuildingSet buildings, int radius)
    {
        AiStructureObservation? headquarters = structures
            .Where(structure => structure.HitPoints > 0 && structure.DefinitionId == buildings.HeadquartersDefinitionId)
            .OrderBy(structure => AiGeometry.GetTile(structure.Position).Y)
            .ThenBy(structure => AiGeometry.GetTile(structure.Position).X)
            .ThenBy(structure => structure.Id).FirstOrDefault();
        if (headquarters is null)
        {
            return new Dictionary<int, Point>();
        }

        Point anchor = AiGeometry.GetTile(headquarters.Position);
        var result = new Dictionary<int, Point> { [buildings.HeadquartersDefinitionId] = anchor };
        int[] roles =
        [
            buildings.PowerStationDefinitionId,
            buildings.OilExtractorDefinitionId,
            buildings.VehicleFactoryDefinitionId,
            buildings.WeaponsBuildingDefinitionId,
            buildings.InfantryFactoryDefinitionId,
            buildings.ResearchBuildingDefinitionId,
        ];
        foreach (int definition in roles)
        {
            AiStructureObservation? existing = structures
                .Where(structure => structure.HitPoints > 0 && structure.DefinitionId == definition &&
                    BuildingSiteChecker.GetChebyshevDistance(anchor, AiGeometry.GetTile(structure.Position)) <= radius)
                .OrderBy(structure => BuildingSiteChecker.GetChebyshevDistance(anchor, AiGeometry.GetTile(structure.Position)))
                .ThenBy(structure => AiGeometry.GetTile(structure.Position).Y)
                .ThenBy(structure => AiGeometry.GetTile(structure.Position).X)
                .ThenBy(structure => structure.Id).FirstOrDefault();
            if (existing is not null)
            {
                result.Add(definition, AiGeometry.GetTile(existing.Position));
            }
        }

        return result;
    }

    /// <summary>Finds a free traffic origin near a deployed headquarters without searching from inside its footprint.</summary>
    /// <param name="spatial">The spatial queries of the decision.</param>
    /// <param name="definitionId">The unit whose routes are searched.</param>
    /// <param name="headquarters">The headquarters anchor.</param>
    /// <param name="skipEnclosedOrigins">
    /// Whether an origin whose routes never leave the neighborhood of the headquarters is passed over for the next free
    /// one. A camp that grew around its headquarters can enclose a free tile beside it: on MLTI_02 (Ashborn) the first
    /// free origin reached 9 tiles from minute 22 on, and the camp defense found no entrance of its camp. Without an
    /// origin that leaves the neighborhood, the first free one is taken.
    /// </param>
    /// <returns>The route costs from the origin.</returns>
    public static AiPathCostMap FindTrafficReach(AiSpatialQueries spatial, int definitionId, Point headquarters,
        bool skipEnclosedOrigins = false)
    {
        AiPathCostMap? enclosed = null;

        // The bounded neighborhood includes the headquarters footprint and its immediate access lanes.
        for (int radius = 1; radius <= OriginRadiusInTiles; radius++)
        {
            for (int row = headquarters.Y - radius; row <= headquarters.Y + radius; row++)
            {
                for (int column = headquarters.X - radius; column <= headquarters.X + radius; column++)
                {
                    var anchor = new Point(column, row);
                    if (BuildingSiteChecker.GetChebyshevDistance(anchor, headquarters) != radius)
                    {
                        continue;
                    }

                    AiPathCostMap reach = spatial.FindPathCosts(definitionId, anchor, int.MaxValue);
                    if (reach.GetCost(anchor) is null)
                    {
                        continue;
                    }

                    if (!skipEnclosedOrigins || LeavesNeighborhood(reach, headquarters))
                    {
                        return reach;
                    }

                    enclosed ??= reach;
                }
            }
        }

        return enclosed ?? spatial.FindPathCosts(definitionId, headquarters, int.MaxValue);
    }

    /// <summary>Checks whether routes reach a tile just beyond the neighborhood searched for a traffic origin.</summary>
    /// <param name="reach">The route costs from an origin.</param>
    /// <param name="headquarters">The headquarters anchor.</param>
    /// <returns>Whether a tile one beyond <see cref="OriginRadiusInTiles"/> is reached.</returns>
    private static bool LeavesNeighborhood(AiPathCostMap reach, Point headquarters)
    {
        const int distance = OriginRadiusInTiles + 1;
        var ring = new Rectangle(headquarters.X - distance, headquarters.Y - distance, 2 * distance + 1,
            2 * distance + 1);
        return reach.GetReachedAnchors(ring)
            .Any(reached => BuildingSiteChecker.GetChebyshevDistance(reached.Anchor, headquarters) == distance);
    }
}
