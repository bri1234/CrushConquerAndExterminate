using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Coordinates the final approach from assembly to one objective, keeping one retreat decision.</summary>
internal sealed class FlankPlan
{
    internal const int MaximumDelay = 10 * GameRules.TicksPerSecond;
    private const int MinimumSize = 12;
    private const int Contact = SquadTargeting.EngagementRadiusInTiles;
    private readonly SquadOrders _mainOrders = new();
    private readonly SquadOrders _wingOrders = new();
    private readonly HashSet<Guid> _wing;
    private readonly Point _bend;
    private readonly Point _goal;
    private readonly int _mainStart;
    private readonly int _wingStart;
    private readonly int _deadline;
    private readonly int _initialCount;
    private int? _mainArrival;
    private int? _wingArrival;
    private int _nextCheck;
    private bool _turned;

    /// <summary>Holds the faster group at assembly for at most ten seconds.</summary>
    private FlankPlan(AiMobileObservation[] wing, int count, Point bend, Point goal, int tick, int main, int flank)
    {
        _wing = wing.Select(unit => unit.Id).ToHashSet();
        _initialCount = count;
        _bend = bend;
        _goal = goal;
        _mainStart = tick + Math.Max(0, flank - main);
        _wingStart = tick + Math.Max(0, main - flank);
        _deadline = tick + Math.Max(main, flank) + MaximumDelay;
        _nextCheck = tick + 2 * GameRules.TicksPerSecond;
    }

    /// <summary>Tries both sides of the last approach, rejecting shared corridors and exposed routes.</summary>
    internal static FlankPlan? TryCreate(DecisionContext context, AiMobileObservation[] members, Point start, Point goal)
    {
        int dx = goal.X - start.X, dy = goal.Y - start.Y;
        int span = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (members.Length < MinimumSize || span < 16 || span > 32 ||
            UnitMovement.GroundDefinitionId(context.World.Faction) is not int chassis) return null;

        var ordered = members.OrderByDescending(Speed).ThenBy(unit => unit.Id).ToArray();
        var wing = ordered[..(ordered.Length / 3)];
        var main = ordered[wing.Length..];
        AiSpatialQueries spatial = context.World.Spatial;
        var direct = spatial.FindPath(chassis, start, goal);
        if (direct.Cost is not int cost || !Safe(context, main, direct.Tiles)) return null;

        int mainTicks = Duration(main, cost);
        foreach (int side in new[] { 1, -1 })
        {
            Point bend = new(start.X + (dx - side * dy) / 2, start.Y + (dy + side * dx) / 2);
            var first = spatial.FindPath(chassis, start, bend);
            var last = spatial.FindPath(chassis, bend, goal);
            if (first.Cost is not int a || last.Cost is not int b) continue;

            int wingTicks = Duration(wing, a + b);
            Point[] alternate = [.. first.Tiles, .. last.Tiles];
            if (!CanSplit(direct.Tiles, alternate, mainTicks, wingTicks) || !Safe(context, wing, alternate)) continue;

            context.World.Decisions.Record(nameof(CombatManager), "SplitAttack", "two safe approaches",
                values: new Dictionary<string, object?> { ["delay"] = Math.Abs(mainTicks - wingTicks) });
            return new FlankPlan(wing, members.Length, bend, goal, context.CurrentTick, mainTicks, wingTicks);
        }

        return null;
    }

    /// <summary>Rejects paths that share a crossing away from the start or objective.</summary>
    internal static bool CanSplit(IReadOnlyList<Point> direct, IReadOnlyList<Point> alternate, int main, int flank)
    {
        if (Math.Abs(main - flank) > MaximumDelay || direct.Count < 12 || alternate.Count < 12) return false;

        return !direct.Skip(5).Take(direct.Count - 10).Any(tile =>
            alternate.Any(other => SquadTargeting.SquaredDistance(other, tile) <= 4));
    }

    /// <summary>Rechecks threats and passability and joins the groups for normal combat on arrival or failure.</summary>
    internal bool Advance(DecisionContext context, AiMobileObservation[] members, bool hit)
    {
        int tick = context.CurrentTick;
        var main = members.Where(unit => !_wing.Contains(unit.Id)).ToArray();
        var wing = members.Where(unit => _wing.Contains(unit.Id)).ToArray();
        if (main.Length == 0 || wing.Length == 0 || members.Length < _initialCount || hit || tick >= _deadline)
            return Finish(context, members, "contact or timeout");

        Point front = Center(main), side = Center(wing);
        if (Near(side, _bend, 4)) _turned = true;
        if (Near(front, _goal, Contact)) _mainArrival ??= tick;
        if (_turned && Near(side, _goal, Contact)) _wingArrival ??= tick;
        if (_mainArrival.HasValue && _wingArrival.HasValue)
            return Finish(context, members, "both groups arrived");

        if (tick - (_mainArrival ?? _wingArrival ?? tick) > MaximumDelay)
            return Finish(context, members, "arrival gap");

        if (tick >= _nextCheck)
        {
            _nextCheck = tick + 2 * GameRules.TicksPerSecond;
            if (!Open(context, main, front, _goal) || !Open(context, wing, side, _turned ? _goal : _bend) ||
                !_turned && !Open(context, wing, _bend, _goal))
                return Finish(context, members, "route unsafe");
        }

        if (tick >= _mainStart) _mainOrders.Move(context, main, _goal);
        if (tick >= _wingStart) _wingOrders.Move(context, wing, _turned ? _goal : _bend);
        return true;
    }

    /// <summary>Reports the actual gap only when both centers reached engagement range.</summary>
    private bool Finish(DecisionContext context, AiMobileObservation[] members, string reason)
    {
        context.World.Decisions.Record(nameof(CombatManager), "FlankEnded", reason,
            values: new Dictionary<string, object?>
            {
                ["gap"] = _mainArrival is int a && _wingArrival is int b ? Math.Abs(a - b) : null,
                ["lost"] = Math.Max(0, _initialCount - members.Length),
                ["reason"] = reason,
            });
        return false;
    }

    /// <summary>Tests the remaining path with current terrain knowledge.</summary>
    private static bool Open(DecisionContext context, AiMobileObservation[] group, Point from, Point to)
    {
        var path = context.World.Spatial.FindPath(group[0].DefinitionId, from, to);
        return path.Status == AiSpatialQueryStatus.Reachable && Safe(context, group, path.Tiles);
    }

    /// <summary>Each group must survive independently and avoid known tower fire.</summary>
    private static bool Safe(DecisionContext context, AiMobileObservation[] group, IReadOnlyList<Point> tiles)
    {
        if (tiles.Count == 0) return false;
        foreach (var tower in context.WorldModel.EnemyStructures.Where(s => CombatPower.Of(s, false) > 0))
        {
            int range = CombatRange.GetRangeInTiles(tower.DefinitionId) + 2;
            if (tiles.Any(tile => Near(tile, AiGeometry.GetTile(tower.Position), range))) return false;
        }

        var force = CombatForce.Of(group);
        foreach (Point tile in new[] { tiles[0], tiles[tiles.Count / 2], tiles[^1] })
        {
            var power = CombatForce.Compare(force, BattleEstimate.EnemiesAround(context.WorldModel, tile));
            if (power.Own == 0 || power.Own < 1.5 * power.Enemy) return false;
        }

        return true;
    }

    /// <summary>Gets the catalog speed used by the movement system.</summary>
    private static int Speed(AiMobileObservation unit) => UnitDefinitionCatalog.Get(unit.DefinitionId).MovementSpeed;

    /// <summary>Converts path cost in tenths of a tile to ticks at the slowest member's speed.</summary>
    private static int Duration(AiMobileObservation[] group, int cost) =>
        (int)((long)cost * CombatDefinition.PixelsPerTile * 32 * GameRules.TicksPerSecond /
            (300 * Math.Max(1, group.Min(Speed))));

    /// <summary>Measures the group's current tile.</summary>
    private static Point Center(AiMobileObservation[] group) => new(
        (int)group.Average(unit => AiGeometry.GetTile(unit.Position).X),
        (int)group.Average(unit => AiGeometry.GetTile(unit.Position).Y));

    /// <summary>Tests arrival in a circular radius.</summary>
    private static bool Near(Point first, Point second, int radius) =>
        SquadTargeting.SquaredDistance(first, second) <= radius * radius;
}
