using GameAi.BuildingPlacement.CampLayout;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Placement;

/// <summary>Measures permitted tanker paths around building footprints, sharing floods within one decision.</summary>
public sealed class TankerRoutes
{
    private readonly AiPathCostMap[] _routes;

    /// <summary>Builds at most two route maps from usable traffic origins beside the supplied structures.</summary>
    public TankerRoutes(AiWorldView world, int tanker, IEnumerable<AiStructureObservation> origins)
    {
        _routes = origins.OrderBy(origin => origin.Id).Take(2)
            .Select(origin => ExistingCampBuildings.FindTrafficReach(world.Spatial, tanker, AiGeometry.GetCell(origin.Position))).ToArray();
    }

    /// <summary>Returns the shortest reachable approach in tile units, or null when no observed route exists.</summary>
    public double? Distance(FixedVector2 destination)
    {
        var tile = AiGeometry.GetCell(destination);
        int? best = null;
        foreach (var route in _routes)
            for (int y = -4; y <= 4; y++)
                for (int x = -4; x <= 4; x++)
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) == 4 && route.GetCost(tile + new Point(x, y)) is { } cost)
                        best = best is null ? cost : Math.Min(best.Value, cost);
        return best / 10.0;
    }
}
