using GameAi.AiBotArgon.Perception;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Temporarily takes two fast units from a gathering army to hit an exposed oil route.</summary>
internal sealed class GroundRaid
{
    private const int Size = 2;
    private const int CheckTicks = 5 * GameRules.TicksPerSecond;
    private const int MissionTicks = 60 * GameRules.TicksPerSecond;
    private readonly HashSet<Guid> _members = [];
    private readonly SquadOrders _orders = new();
    private Guid? _candidate;
    private Guid _target;
    private Point _origin;
    private int _unitCost;
    private int _deadline;
    private int _nextCheck;

    /// <summary>Gets the members unavailable to the main attack.</summary>
    internal IReadOnlySet<Guid> Members => _members;

    /// <summary>Returns control to the gathering or retreating army and limits repeated attempts.</summary>
    internal void Recall(AiWorldView world)
    {
        _candidate = null;
        if (_members.Count == 0) return;

        int survivors = world.OwnUnitObservations.Count(unit => _members.Contains(unit.Id));
        world.Decisions.Record(nameof(CombatManager), "RaidEnded", "return to the army", _target,
            values: new Dictionary<string, object?>
            {
                ["lost"] = (Size - survivors) * _unitCost,
                ["destroyed"] = world.ObservedDestroyedEntityIds.Contains(_target),
            });
        _members.Clear();
        _nextCheck = world.CurrentTick + MissionTicks;
    }

    /// <summary>Starts a short raid only with surplus troops and abandons it when the escape route is threatened.</summary>
    internal void Update(DecisionContext context, AiMobileObservation[] army, int minimum, Point? airTarget)
    {
        int tick = context.CurrentTick;
        if (_members.Count == 0 && army.Length < minimum + Size)
        {
            _candidate = null;
            return;
        }

        if (_members.Count == 0 && tick < _nextCheck) return;

        if (_members.Count == 0)
        {
            _nextCheck = tick + 3 * CheckTicks;
            var pair = SelectPair(army);
            if (pair.Length != Size)
            {
                _candidate = null;
                return;
            }

            _origin = AiGeometry.GetTile(pair[0].Position);
            var target = Targets(context.World, airTarget)
                .Where(t => Distance(t.Tile, _origin) <= 55)
                .OrderBy(t => Distance(t.Tile, _origin)).ThenBy(t => t.Id)
                .Take(3).FirstOrDefault(t => CanStrike(context, pair, t));
            // Require two independent observations before diverting troops from the main force.
            if (target is null || _candidate != target.Id)
            {
                _candidate = target?.Id;
                if (target is not null) _nextCheck = tick + CheckTicks;
                return;
            }

            _candidate = null;
            _target = target.Id;
            _unitCost = ProductionDefinitionCatalog.Get(pair[0].DefinitionId).Cost;
            _members.UnionWith(pair.Select(unit => unit.Id));
            _deadline = tick + MissionTicks;
            _nextCheck = tick + CheckTicks;
            context.World.Decisions.Record(nameof(CombatManager), "GroundRaid", "unguarded oil route", _target);
        }

        var raiders = army.Where(unit => _members.Contains(unit.Id)).ToArray();
        var victim = Targets(context.World, airTarget).FirstOrDefault(target => target.Id == _target);
        if (victim is null || raiders.Length < Size || tick >= _deadline ||
            raiders.Any(unit => unit.HitPoints * 2 < unit.MaximumHitPoints) ||
            tick >= _nextCheck && !CanStrike(context, raiders, victim))
        {
            _orders.Move(context, raiders, _origin);
            Recall(context.World);
            return;
        }

        if (tick >= _nextCheck) _nextCheck = tick + CheckTicks;
        _orders.Attack(context, raiders, [victim]);
    }

    /// <summary>Chooses a healthy pair with the same movement profile, fastest first.</summary>
    internal static AiMobileObservation[] SelectPair(IEnumerable<AiMobileObservation> army)
    {
        var group = army.Where(unit => unit.Kind == ProductionProductKind.Vehicle &&
                unit.HitPoints * 4 >= unit.MaximumHitPoints * 3 && CombatPower.Of(unit, false) > 0)
            .GroupBy(unit => unit.DefinitionId)
            .Where(units => units.Count() >= Size)
            .OrderByDescending(units => UnitDefinitionCatalog.Get(units.Key).MovementSpeed)
            .ThenBy(units => units.Key).FirstOrDefault();
        return group is null ? [] : [.. group.OrderBy(unit => unit.Id).Take(Size)];
    }

    /// <summary>Uses the oil targets visible to both types of raiders and avoids an air raid's objective.</summary>
    private static IEnumerable<SquadTarget> Targets(AiWorldView world, Point? airTarget)
    {
        foreach (var unit in world.VisibleEnemyUnitObservations.Where(unit => unit.IsOilTanker))
        {
            Point tile = AiGeometry.GetTile(unit.Position);
            if (airTarget is null || Distance(tile, airTarget.Value) > 8)
                yield return new SquadTarget(unit.Id, tile, 3, 0, unit, null);
        }

        foreach (var building in world.VisibleEnemyStructureObservations.Where(s => AirRaid.IsOilEconomy(s.DefinitionId)))
        {
            Point tile = AiGeometry.GetTile(building.Position);
            if (airTarget is null || Distance(tile, airTarget.Value) > 8)
                yield return new SquadTarget(building.Id, tile, 3, 0, null, building);
        }
    }

    /// <summary>Requires a reachable approach and return path outside the known enemy firing zones.</summary>
    private bool CanStrike(DecisionContext context, AiMobileObservation[] raiders, SquadTarget target)
    {
        var guards = context.WorldModel.EnemyUnits
            .Where(unit => !unit.IsPositionStale && CombatPower.Of(unit, false) > 0)
            .Select(unit => (AiGeometry.GetTile(unit.Position), Math.Max(8, CombatRange.GetRangeInTiles(unit.DefinitionId))))
            .Concat(context.WorldModel.EnemyStructures.Where(s => CombatPower.Of(s, false) > 0)
                .Select(s => (AiGeometry.GetTile(s.Position), CombatRange.GetRangeInTiles(s.DefinitionId) + 2)))
            .ToArray();
        if (guards.Any(g => Distance(g.Item1, target.Tile) <= g.Item2)) return false;

        foreach (var unit in raiders)
        {
            if (SquadTargeting.ChooseFor(unit, [target]) is null) return false;
            Point start = AiGeometry.GetTile(unit.Position);
            int range = Math.Max(1, CombatRange.GetRangeInTiles(unit.DefinitionId) - 1);
            Point approach = new(target.Tile.X + Math.Sign(start.X - target.Tile.X) * range,
                target.Tile.Y + Math.Sign(start.Y - target.Tile.Y) * range);
            var outward = context.World.Spatial.FindPath(unit.DefinitionId, start, approach);
            var back = context.World.Spatial.FindPath(unit.DefinitionId, approach, _origin);
            if (outward.Status != AiSpatialQueryStatus.Reachable || back.Status != AiSpatialQueryStatus.Reachable ||
                outward.Tiles.Count > 65 || back.Tiles.Count > 65 ||
                outward.Tiles.Concat(back.Tiles).Any(tile => guards.Any(g => Distance(g.Item1, tile) <= g.Item2)))
                return false;
        }

        return true;
    }

    /// <summary>Measures tile separation on the movement grid.</summary>
    private static int Distance(Point a, Point b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
}
