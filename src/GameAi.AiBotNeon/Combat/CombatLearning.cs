using System.Text.Json;
using GameAi.AiBotNeon.Learning;
using GameAi.EconomyModel.Game;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Production;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Measures one accepted attack as a bounded engagement, using only witnessed enemy damage and own losses.</summary>
public sealed class CombatLearning
{
    private const int WindowTicks = 12 * GameRules.TicksPerSecond;
    private Trial? _trial;

    /// <summary>Shares witnessed attack results with the optional route history.</summary>
    public StrategicMemory Memory { get; } = new();
    /// <summary>Gets per-situation corrections; no learning is shared across opponents or matches.</summary>
    public ActionExperience Experience { get; } = new();
    /// <summary>Gets whether an accepted engagement is awaiting a result.</summary>
    public bool Pending => _trial is not null;

    /// <summary>Groups comparable matchups without memorizing entity IDs, coordinates or scenario identities.</summary>
    public static string Context(CombatChoice choice)
    {
        var f = choice.Features;
        var action = choice.ContinuedAction ?? choice.Action;
        return $"{action}:{Math.Min(2, (int)(f[CombatFeatures.LocalPowerShare] * 3))}:" +
            $"{f[CombatFeatures.EnemyVehicles] > 0.3}:{f[CombatFeatures.EnemyAircraft] > 0}:" +
            $"{f[CombatFeatures.RecentDamage] > 0.1}:{f[CombatFeatures.EconomicTarget] >= 0.6}";
    }

    /// <summary>Applies bounded engagement and movement-stall feedback; safe retreats receive no stall penalty.</summary>
    public double Correction(CombatChoice choice, int tick) => Experience.Correction(Context(choice), tick);

    /// <summary>Starts at most one nonoverlapping window after an attack command was accepted.</summary>
    public void Track(AiWorldView world, IReadOnlyList<AiMobileObservation> members, CombatChoice choice)
    {
        members = members.Where(unit => CombatCandidates.Distance(unit.Position, choice.Destination) <= 24).ToArray();
        if (!Experience.Enabled || _trial is not null || members.Count == 0 ||
            choice.Action is not (CombatAction.AttackUnit or CombatAction.AttackStructure or CombatAction.Defend)) return;
        var enemies = world.VisibleEnemyUnitObservations.Cast<IAiObservation>().Concat(world.VisibleEnemyStructureObservations)
            .Where(enemy => enemy.Id == choice.Target || CombatCandidates.Distance(enemy.Position, choice.Destination) <= 16).ToArray();
        _trial = new(Context(choice), world.CurrentTick, choice.Destination, choice.Target, members.Select(Snapshot).OrderBy(member => member.Id).ToArray(),
            enemies.Select(Snapshot).OrderBy(member => member.Id).ToArray());
    }

    /// <summary>Accumulates monotonic observed damage; disappearing enemy contacts do not imply a kill.</summary>
    public void Observe(AiWorldView world, Func<Guid, bool>? isReserved = null)
    {
        if (!Experience.Enabled) { _trial = null; return; }
        if (_trial is not { } trial) return;
        if (trial.Own.Any(member => isReserved?.Invoke(member.Id) == true)) { Cancel(); return; }
        var own = world.OwnUnitObservations.ToDictionary(unit => unit.Id);
        if (trial.Own.Any(member => own.TryGetValue(member.Id, out var unit) &&
            (unit.ContainerEntityId is not null || unit.RepairBayState != GameCoreLib.Entity.RepairBayState.None)))
        { Cancel(); return; }
        var enemies = world.VisibleEnemyUnitObservations.Cast<IAiObservation>().Concat(world.VisibleEnemyStructureObservations)
            .ToDictionary(enemy => enemy.Id);
        var ours = trial.Own.Select(member => member with
        { Minimum = Math.Min(member.Minimum, own.TryGetValue(member.Id, out var unit) ? unit.HitPoints : 0) }).ToArray();
        var theirs = trial.Enemies.Select(member => member with
        { Minimum = Math.Min(member.Minimum, enemies.TryGetValue(member.Id, out var enemy) ? CombatStrength.Health(enemy) :
            world.ObservedDestroyedEntityIds.Contains(member.Id) ? 0 : member.Minimum) }).ToArray();
        _trial = trial with { Own = ours, Enemies = theirs };
        if (world.CurrentTick - trial.Tick < WindowTicks) return;

        Finish(world.CurrentTick);
    }

    /// <summary>Closes a sufficiently observed attack before a different action can contaminate its feedback.</summary>
    public void Finish(int tick)
    {
        if (_trial is not { } trial) return;
        if (tick - trial.Tick < 2 * GameRules.TicksPerSecond) { Cancel(); return; }
        double lost = trial.Own.Sum(DamageValue), gained = trial.Enemies.Sum(DamageValue);
        // Normalize by exposed own value so expensive losses cannot be hidden by a large reserve army.
        double budget = Math.Max(1, trial.Own.Sum(member => member.Value));
        double reward = Math.Clamp((gained - lost) / budget, -1, 1);
        Experience.Record(trial.Context, tick, reward);
        Memory.Record(trial.Destination, tick, reward, "attack", trial.Target);
        _trial = null;
    }

    /// <summary>Discards attribution if higher-priority work redirects the group.</summary>
    public void Cancel() => _trial = null;

    /// <summary>Values damage by public replacement cost and the health present when the trial began.</summary>
    private static double DamageValue(Member member) => member.Value * (member.Initial - member.Minimum) / Math.Max(1.0, member.Initial);

    /// <summary>Captures permitted health and a public cost without retaining engine entities.</summary>
    private static Member Snapshot(IAiObservation entity)
    {
        int id = entity is AiMobileObservation unit ? unit.DefinitionId : ((AiStructureObservation)entity).DefinitionId;
        double value = ProductionDefinitionCatalog.TryGet(id, out var product) ? Math.Max(1, product.Cost) : Math.Max(1, CombatStrength.Health(entity));
        return new(entity.Id, CombatStrength.Health(entity), CombatStrength.Health(entity), value);
    }

    /// <summary>Persists the pending engagement and experience for exact continuation.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new State(Experience.SaveState(), _trial, Memory.SaveState()));

    /// <summary>Restores bounded detached feedback state.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<State>(state);
        if (saved.Trial is { } trial && (trial.Own.Length > 48 || trial.Enemies.Length > 4096 || trial.Tick < 0 ||
            trial.Own.Concat(trial.Enemies).Any(member => !double.IsFinite(member.Value) || member.Value <= 0 || member.Initial < 0 || member.Minimum < 0)))
            throw new InvalidDataException("Invalid engagement trial.");
        Experience.RestoreState(saved.Experience);
        Memory.RestoreState(saved.Memory);
        _trial = saved.Trial;
    }

    /// <summary>Stores observed damage without requiring future visibility.</summary>
    private sealed record Member(Guid Id, int Initial, int Minimum, double Value);
    /// <summary>Represents one group decision and its originally exposed forces.</summary>
    private sealed record Trial(string Context, int Tick, GameCoreLib.Numerics.FixedVector2 Destination, Guid? Target, Member[] Own, Member[] Enemies);
    /// <summary>Defines both learned and not-yet-evaluated state.</summary>
    private sealed record State(JsonElement Experience, Trial? Trial, JsonElement Memory);
}
