using GameAi.AiBotNeon.Air;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Managers.Strategy;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Measures real effects and controller cost without retaining full recordings.</summary>
internal sealed class LeagueObserver : IMatchObserver, ISimulationEventSink, IAiDiagnosticsSink
{
    public ISimulationEventSink SimulationEvents => this;
    public IAiDiagnosticsSink AiDiagnostics => this;
    internal Action<int, GameCommand>? Order { get; set; }
    internal Action<DamageableEntity, int>? DamageBy { get; set; }
    private readonly HashSet<Guid> _raiders = [];
    private readonly HashSet<Guid> _passengers = [];
    internal int RaidDamage { get; private set; }
    internal int PassengerDamage { get; private set; }
    internal int LastDamage { get; private set; }
    /// <summary>Tracks the player's own pressure independently of incoming or unrelated damage.</summary>
    internal int LastOutgoingDamage { get; private set; }
    internal int Damage { get; private set; }
    internal string? Violation { get; private set; }
    internal int Illegal { get; private set; }
    internal bool Conflict { get; private set; }
    internal List<long> Times { get; } = [];
    internal HashSet<string> Strategies { get; } = [];
    private int _lastDecision = -1;
    private CombatManager _combat = null!;
    private AirMissionManager _air = null!;
    private ExplorationManager _exploration = null!;
    private StrategyManager _strategy = null!;

    /// <inheritdoc/>
    public void OnStarted(HeadlessMatch match)
    {
        _combat = DecisionTrials.Manager<CombatManager>(match);
        _air = DecisionTrials.Manager<AirMissionManager>(match);
        _exploration = DecisionTrials.Manager<ExplorationManager>(match);
        _strategy = DecisionTrials.Manager<StrategyManager>(match);
    }

    /// <inheritdoc/>
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
    {
        if (match.CurrentTick != _lastDecision) return;
        if (DamageBy != null)
        {
            if (_air.Raid != null) _raiders.UnionWith(_air.Raid.Members);
            if (_air.Transport is { Delivered: > 0 } mission)
                _passengers.UnionWith(match.State.Map.Entities.OfType<MobileEntity>().Where(unit =>
                    mission.Passengers.Contains(unit.Id) && unit.ContainerEntityId == null).Select(unit => unit.Id));
        }
        Conflict |= _combat.ClaimedUnits.Overlaps(_air.ClaimedUnits) ||
            _combat.ClaimedUnits.Overlaps(_exploration.ClaimedUnits) ||
            _air.ClaimedUnits.Overlaps(_exploration.ClaimedUnits);
        if (Conflict && Violation == null) Violation = $"ownership overlap at {match.CurrentTick}";
        if (_strategy.Controller.Current is { } plan) Strategies.Add(plan.Kind.ToString());
    }

    /// <inheritdoc/>
    public void OnThink(AiThinkRecord record)
    {
        if (record.PlayerId != 1 || record.Phase != AiThinkPhase.Think) return;
        _lastDecision = record.Tick;
        Times.Add(record.ElapsedMicroseconds);
        Illegal += record.RejectedCommands;
        if (record.RejectedCommands != 0) Violation ??= $"rejected at {record.Tick}";
    }

    /// <inheritdoc/>
    public void OnDecision(AiDecisionRecord record) { }

    /// <inheritdoc/>
    public void OnCommandApplied(int tick, GameCommand command, bool accepted)
    {
        if (accepted && command.PlayerId == 1) Order?.Invoke(tick, command);
        if (!accepted && command.PlayerId == 1)
        {
            Illegal++;
            Violation ??= $"rejected at {tick}: {command}";
        }
    }

    /// <inheritdoc/>
    public void OnDamage(int tick, DamageableEntity target, int amount, int? attackerOwnerId, DamageableEntity? attacker)
    {
        if (amount <= 0) return;
        LastDamage = tick;
        if (attackerOwnerId == 1 && target.OwnerId == 2)
        {
            LastOutgoingDamage = tick;
            Damage += amount;
            if (attacker != null)
            {
                DamageBy?.Invoke(attacker, amount);
                if (_raiders.Contains(attacker.Id)) RaidDamage += amount;
                if (_passengers.Contains(attacker.Id)) PassengerDamage += amount;
            }
        }
    }

    /// <inheritdoc/>
    public void OnDestroyed(int tick, DamageableEntity victim, EntityDeathCause cause, int? killerOwnerId, DamageableEntity? killer) { }
}
