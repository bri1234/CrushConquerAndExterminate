using GameAi.AiBotNeon.Combat;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Planning;

/// <summary>Evidence for the sampled ground unit and the target's firing approaches.</summary>
public enum GroundAccess { Open, Congested, Unexplored, Inconclusive, Blocked }

/// <summary>One bounded observation, valid only for the selected movement type and current geography.</summary>
public sealed record RouteEvidence(GroundAccess Access, int Cost, int Definition, int Queries)
{
    /// <summary>Octile cost limit above which an airlift may save enough travel to justify loading.</summary>
    public static int DetourThreshold(double directTiles) => (int)(directTiles * 18 + 200);

    /// <summary>Preserves uncertainty when only some of the firing approaches could be ruled out.</summary>
    public static RouteEvidence Inspect(AiWorldView world, AiMobileObservation? unit, FixedVector2 target)
    {
        if (unit is null) return new(GroundAccess.Inconclusive, 0, 0, 0);

        var start = AiGeometry.GetCell(unit.Position);
        var status = GroundAccess.Blocked;
        int queries = 0;
        foreach (var cell in CombatCandidates.ApproachCells(world, unit, target))
        {
            var result = world.Spatial.FindPathCost(unit.DefinitionId, start, cell, 16384);
            queries++;
            if (result.Status == AiSpatialQueryStatus.Reachable)
                return new(unit.BlockedMovementTicks >= 100 ? GroundAccess.Congested : GroundAccess.Open,
                    result.Cost ?? 0, unit.DefinitionId, queries);

            if (result.Status == AiSpatialQueryStatus.BudgetExceeded) status = GroundAccess.Inconclusive;
            if (result.Status == AiSpatialQueryStatus.Unknown && status != GroundAccess.Inconclusive)
                status = GroundAccess.Unexplored;
        }
        return new(queries == 0 ? GroundAccess.Inconclusive : status, 0, unit.DefinitionId, queries);
    }
}
