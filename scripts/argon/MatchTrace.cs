using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Multiplayer;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Production;

/// <summary>Samples both players once per simulation second, including long gaps between tanker unloads.</summary>
internal sealed class MatchTrace : IMatchObserver, IAiDiagnosticsSink
{
    private readonly Dictionary<Guid, int> _cargo = [];
    private readonly int[] _lastDelivery = new int[2];
    private readonly int[] _idle = new int[2];

    public int[] FirstAttack { get; } = new int[2];
    public int[] FirstDelivery { get; } = new int[2];
    public int[] FirstInterruption { get; } = new int[2];
    public List<object> Samples { get; } = [];
    public List<object> Decisions { get; } = [];

    /// <inheritdoc/>
    IAiDiagnosticsSink IMatchObserver.AiDiagnostics => this;

    /// <inheritdoc/>
    public void OnStarted(HeadlessMatch match) { }

    /// <inheritdoc/>
    public void OnThink(AiThinkRecord record) { }

    /// <summary>Keeps only tactical decisions needed to compare sorties, raids and coordinated attacks.</summary>
    public void OnDecision(AiDecisionRecord record)
    {
        if (record.PlayerId != 1) return;

        if (record.Decision == "ApproveAttack")
        {
            Decisions.Add(new { record.Tick, record.Decision, reason = record.Values["reason"],
                responseTicks = record.Values.GetValueOrDefault("responseTicks") });
        }
        else if (record.Decision is "GroundRaid" or "RaidEnded" or "SortieEnded" or "TargetCleared"
            or "SplitAttack" or "FlankEnded" or "DefenseWon")
        {
            Decisions.Add(new { record.Tick, record.Decision, record.SubjectId, record.Values });
        }
    }

    /// <inheritdoc/>
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
    {
        if (match.CurrentTick % 20 == 0) Sample(match);
    }

    /// <summary>Counts factory-seconds without orders and records a snapshot each minute.</summary>
    private void Sample(HeadlessMatch match)
    {
        int time = match.CurrentTick / 20;
        var state = match.State;
        foreach (var player in state.Production.Players.Values)
        {
            int p = player.PlayerId - 1;
            int army = 0;
            foreach (var entity in state.Map.Entities)
            {
                if (entity.OwnerId != player.PlayerId) continue;
                if (entity is Building { ProducesMobileUnits: true, State: StructureState.Operational } &&
                    !state.Production.Orders.Any(o => o.ProducerEntityId == entity.Id && !o.IsPaused))
                    _idle[p]++;

                if (entity is Vehicle { IsTanker: true } tanker)
                {
                    if (_cargo.GetValueOrDefault(entity.Id) > tanker.TankContent)
                    {
                        if (FirstDelivery[p] == 0) FirstDelivery[p] = time;
                        _lastDelivery[p] = time;
                    }
                    _cargo[entity.Id] = tanker.TankContent;
                }

                if (entity is not MobileEntity unit) continue;
                if (FirstAttack[p] == 0 && (unit.IsFiring || unit.AttackCooldownTicks > 0))
                    FirstAttack[p] = time;
                if (time % 60 == 0 && CombatLoadoutResolver.TryResolve(unit, out var combat) && combat.IsArmed &&
                    ProductionDefinitionCatalog.TryGet(unit.DefinitionId, out var product))
                    army += product.Cost;
            }

            if (_lastDelivery[p] > 0 && time - _lastDelivery[p] == 90 && FirstInterruption[p] == 0)
                FirstInterruption[p] = time;

            if (time % 60 == 0)
                Samples.Add(new { time, p, army, idle = _idle[p], player.Resources, player.EarnedResources,
                    spent = 5000 + player.EarnedResources - player.Resources, player.Kills, player.Losses });
        }
    }
}
