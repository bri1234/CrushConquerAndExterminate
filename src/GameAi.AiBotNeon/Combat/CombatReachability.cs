using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Shares exact failed-route proofs within one borrowed combat decision, preserving the original A* node limit.</summary>
internal sealed class CombatReachability(AiWorldView world, AiMobileObservation unit)
{
    private const int MaximumExpandedNodes = 4096;
    private readonly Dictionary<Point, bool> _answers = [];
    private AiPathCostMap? _costs;
    private (Point Anchor, int Cost)[]? _reached;

    /// <summary>Returns the original first reachable approach without repeating searches that provably exceed their budget.</summary>
    internal FixedVector2? Reach(FixedVector2 target)
    {
        var start = AiGeometry.GetCell(unit.Position);
        foreach (var point in CombatCandidates.ApproachCells(world, unit, target))
        {
            if (!_answers.TryGetValue(point, out bool reachable))
            {
                if (CannotReachWithinBudget(point)) reachable = false;
                else
                {
                    var result = world.Spatial.FindPathCost(unit.DefinitionId, start, point, MaximumExpandedNodes);
                    reachable = result is { Status: AiSpatialQueryStatus.Reachable, Cost: not null };
                    if (result.Status == AiSpatialQueryStatus.BudgetExceeded && _costs is null)
                    {
                        _costs = world.Spatial.FindPathCosts(unit.DefinitionId, start, int.MaxValue);
                        _reached = _costs.GetReachedAnchors(new Rectangle(0, 0, _costs.WidthInTiles, _costs.HeightInTiles)).ToArray();
                    }
                }
                _answers.Add(point, reachable);
            }
            if (reachable) return AiGeometry.GetPosition(point);
        }
        return null;
    }

    /// <summary>Counts a lower bound on nodes A* must expand before its goal; ambiguous ties still use the original query.</summary>
    private bool CannotReachWithinBudget(Point target)
    {
        if (_costs is null) return false;
        if (_costs.GetCost(target) is not { } targetCost) return true;
        int earlierNodes = 0;
        foreach (var reached in _reached!)
        {
            int horizontal = Math.Abs(reached.Anchor.X - target.X);
            int vertical = Math.Abs(reached.Anchor.Y - target.Y);
            int heuristic = 10 * Math.Max(horizontal, vertical) + 4 * Math.Min(horizontal, vertical);
            // The game's consistent octile heuristic must expand every reachable node with
            // optimal g+h strictly below the goal cost. Equal priorities depend on Y/X ties;
            // leave those cases to A*. The goal itself is never counted by this strict test.
            if ((long)reached.Cost + heuristic < targetCost && ++earlierNodes > MaximumExpandedNodes)
                return true;
        }
        return false;
    }
}
