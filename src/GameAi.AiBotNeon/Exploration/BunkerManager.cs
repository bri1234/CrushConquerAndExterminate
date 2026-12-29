using System.Text.Json;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Managers;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildingPlacement.Common;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Exploration;

/// <summary>Claims a nearby observed bunker with one technician while preserving other managers' reservations.</summary>
public sealed class BunkerManager(Func<Guid, bool> reserved) : GameManager
{
    private EconomyDefinitions _definitions = null!;
    private int _technicianProduct;
    private Guid? _target;
    private Guid? _technician;
    private int _since;
    private int _nextSearch;
    private readonly Dictionary<Guid, int> _postponed = [];

    /// <summary>Identifies the technician whose bunker order must not be overwritten.</summary>
    public bool IsReserved(Guid id) => _technician == id;

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        _definitions = GameEconomyDefinitions.Capture(world);
        _technicianProduct = CampBuildingSet.Resolve(world.Faction).TechnicianDefinitionId;
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands)
    {
        var home = world.OwnStructureObservations.FirstOrDefault()?.Position;
        if (home is null) return;
        var bunkers = world.CreateMapSnapshot().TechBunkers;
        var target = bunkers.FirstOrDefault(bunker => bunker.Id == _target);
        var technician = world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == _technician);
        if (_target is not null && (target is null || target.IsOpened ||
            world.CurrentTick - _since >= 120 * GameRules.TicksPerSecond ||
            !Safe(world, technician?.Position ?? home.Value, target.Position)))
        {
            if (technician is not null && technician.TargetEntityId == _target && !reserved(technician.Id))
            {
                if (commands.RemainingBudget == 0) return;
                if (!commands.Move(technician.Id, home.Value).Accepted) return;
            }
            _postponed[_target.Value] = world.CurrentTick + 60 * GameRules.TicksPerSecond;
            _target = null;
            _technician = null;
        }
        if (world.CurrentTick >= _nextSearch && _target is null)
        {
            _nextSearch = world.CurrentTick + 10 * GameRules.TicksPerSecond;
            foreach (var id in _postponed.Where(pair => pair.Value <= world.CurrentTick).Select(pair => pair.Key).ToArray()) _postponed.Remove(id);
            target = bunkers.Where(bunker => !bunker.IsOpened && !_postponed.ContainsKey(bunker.Id) &&
                    CombatCandidates.Distance(home.Value, bunker.Position) <= 45 && Safe(world, home.Value, bunker.Position))
                .OrderBy(bunker => CombatCandidates.Distance(home.Value, bunker.Position)).ThenBy(bunker => bunker.Id)
                .FirstOrDefault(bunker => Reachable(world, home.Value, bunker.Position));
            if (target is not null) { _target = target.Id; _since = world.CurrentTick; }
        }
        if (_target is null || target is null) return;
        technician = world.OwnUnitObservations.Where(unit => unit.DefinitionId == _technicianProduct &&
                !reserved(unit.Id) && !unit.IsLeavingProducer && !unit.IsDormant && CombatStrength.HealthFraction(unit) >= 0.65 && unit.ContainerEntityId is null &&
                (unit.PendingActionKind is null || unit.TargetEntityId == _target))
            .OrderByDescending(unit => unit.Id == _technician).ThenBy(unit => unit.Id)
            .FirstOrDefault(unit => Safe(world, unit.Position, target.Position) && CombatCandidates.Reach(world, unit, target.Position) is not null);
        _technician = technician?.Id;
        if (technician is null || technician.TargetEntityId == _target || commands.RemainingBudget == 0) return;
        if (commands.EnterTechBunker(technician.Id, target.Id).Accepted)
            world.Decisions.Record(Name, "ClaimBunker", "observed safe and reachable bunker", targetId: target.Id);
    }

    /// <summary>Adds at most one affordable technician, including research prerequisites, through normal production.</summary>
    public StrategyPlan Apply(AiWorldView world, StrategyObservation observation, StrategyPlan plan) => _target is null ? plan :
        SupportProduction.Apply(world, observation, _definitions, plan, [(_technicianProduct, 1)]);

    /// <summary>Finds a passable approach outside the occupied bunker tile from an exit around the camp.</summary>
    private bool Reachable(AiWorldView world, FixedVector2 home, FixedVector2 bunker)
    {
        foreach (var offset in new[] { new Microsoft.Xna.Framework.Point(1, 0), new(-1, 0), new(0, 1), new(0, -1) })
            foreach (var exit in new[] { new Microsoft.Xna.Framework.Point(6, 0), new(-6, 0), new(0, 6), new(0, -6) })
                if (world.Spatial.FindPathCost(_technicianProduct, AiGeometry.GetCell(home) + exit,
                    AiGeometry.GetCell(bunker) + offset, 4096).Status == AiSpatialQueryStatus.Reachable) return true;
        return false;
    }

    /// <summary>Checks visible armed pressure along the direct corridor and at both endpoints.</summary>
    private static bool Safe(AiWorldView world, FixedVector2 start, FixedVector2 end)
    {
        for (int step = 0; step <= 8; step++)
        {
            var point = FixedVector2.FromPixels(
                (int)((start.X.RawValue + (end.X.RawValue - start.X.RawValue) * step / 8) >> Fixed64.FractionalBits),
                (int)((start.Y.RawValue + (end.Y.RawValue - start.Y.RawValue) * step / 8) >> Fixed64.FractionalBits));
            if (world.VisibleEnemyUnitObservations.Cast<IAiObservation>().Concat(world.VisibleEnemyStructureObservations)
                .Any(enemy => CombatStrength.Power(enemy) > 0 && CombatCandidates.Distance(enemy.Position, point) <= 14)) return false;
        }
        return true;
    }

    /// <summary>Captures the current assignment and bounded retry delays.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new State(_target, _technician, _since, _nextSearch, _postponed));

    /// <summary>Restores the assignment without accessing game entities.</summary>
    public override void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<State>(state);
        _target = saved.Target; _technician = saved.Technician; _since = saved.Since; _nextSearch = saved.NextSearch;
        _postponed.Clear();
        foreach (var pair in saved.Postponed) _postponed.Add(pair.Key, pair.Value);
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries) => entries.Add(new(Name, "Bunker",
        new Dictionary<string, object?> { ["target"] = _target, ["technician"] = _technician }));

    /// <summary>Contains only detached observation identities and timing.</summary>
    private sealed record State(Guid? Target, Guid? Technician, int Since, int NextSearch, Dictionary<Guid, int> Postponed);
}
