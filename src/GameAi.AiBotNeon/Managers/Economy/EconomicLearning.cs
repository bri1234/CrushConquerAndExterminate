using System.Text.Json;
using GameAi.AiBotNeon.Learning;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Managers.Economy;

/// <summary>Measures isolated tanker investments after completion; concurrent income changes cancel attribution.</summary>
public sealed class EconomicLearning
{
    private Trial? _trial;
    /// <summary>Gets bounded per-context investment experience.</summary>
    public ActionExperience Experience { get; } = new();
    /// <summary>Gets trials discarded because outcomes could not be attributed conservatively.</summary>
    public int CancelledTrials { get; private set; }

    /// <summary>Adjusts only legal tanker-production candidates with a matching observed economic context.</summary>
    public double Correction(EconomyDecisionContext context, EconomyActionCandidate candidate) =>
        candidate.Action is null ? Experience.Correction("production-wait", context.Observation.Tick) :
        candidate.Action is { Kind: EconomyActionKind.Produce } action && context.Definitions.Products[action.ProductId].IsTanker
            ? Experience.Correction(Key(context), context.Observation.Tick) : 0;

    /// <summary>Starts one accepted investment only when no other income-changing work is in flight.</summary>
    public void Track(EconomyDecisionContext context, EconomyActionIntent intent)
    {
        if (!Experience.Enabled || !ChangesIncome(context, intent.Action)) return;
        if (_trial is not null) { Cancel(); return; }
        var action = intent.Action;
        if (action.Kind != EconomyActionKind.Produce || !context.Definitions.Products[action.ProductId].IsTanker || action.Quantity != 1 ||
            context.Observation.Sources.All(source => source.ExtractorId == 0 || source.Oil == 0) ||
            context.Observation.Orders.Any(order => ChangesIncome(context, new(EconomyActionKind.Produce, order.ProductId))) ||
            context.PendingActions.Any(pending => pending.Intent.Id != intent.Id && ChangesIncome(context, pending.Intent.Action))) return;
        _trial = new(intent.Id, Key(context), action.ProductId, context.Observation.Tick,
            context.Observation.UnitCount(action.ProductId), context.Observation.Metrics.IncomePerSecond,
            Infrastructure(context), null, 0, 0);
    }

    /// <summary>Requires completed production and thirty seconds of income evidence with unchanged extraction infrastructure.</summary>
    public void Observe(EconomyDecisionContext context)
    {
        if (!Experience.Enabled) { _trial = null; return; }
        if (_trial is not { } trial) return;
        int tick = context.Observation.Tick;
        if (Infrastructure(context) != trial.Infrastructure || context.Feedback.Any(feedback => feedback.IntentId == trial.Intent && feedback.Status == EconomyActionStatus.Rejected) ||
            tick - trial.StartTick > 180 * context.Definitions.TicksPerSecond || context.Observation.UnitCount(trial.Product) < trial.InitialCount)
        { Cancel(); return; }
        int count = context.Observation.UnitCount(trial.Product);
        if (count > trial.InitialCount + 1 || trial.CompletedTick is not null && count != trial.InitialCount + 1) { Cancel(); return; }
        if (count == trial.InitialCount) return;
        if (trial.CompletedTick is null)
        {
            _trial = trial with { CompletedTick = tick };
            return;
        }
        trial = trial with { IncomeSum = trial.IncomeSum + context.Observation.Metrics.IncomePerSecond, Samples = trial.Samples + 1 };
        _trial = trial;
        if (tick - trial.CompletedTick < 30 * context.Definitions.TicksPerSecond) return;
        double gain = trial.IncomeSum / trial.Samples - trial.BaselineIncome;
        Experience.Record(trial.Context, tick, Math.Clamp(gain / Math.Max(5, trial.BaselineIncome), -1, 1));
        _trial = null;
    }

    /// <summary>Separates income shortfall, transport blockage and current fleet size without map identities.</summary>
    private static string Key(EconomyDecisionContext context)
    {
        int tankers = context.Observation.Units.Where(pair => context.Definitions.Products[pair.Key].IsTanker).Sum(pair => pair.Value.Available);
        return $"tanker:{context.Observation.Metrics.IncomePerSecond < context.Demand.Capacity.DesiredIncomePerSecond}:" +
            $"{context.Observation.Metrics.BlockedTankerFraction > 0.25}:{Math.Min(3, tankers / 2)}";
    }

    /// <summary>Identifies investments which invalidate a tanker's isolated before/after income comparison.</summary>
    private static bool ChangesIncome(EconomyDecisionContext context, EconomyAction action)
    {
        int productId = action.ProductId;
        if (action.Kind is EconomyActionKind.Upgrade or EconomyActionKind.ResumeUpgrade)
            productId = context.Observation.Buildings.FirstOrDefault(building => building.Id == action.TargetId || building.Id == action.ProducerId)?.DefinitionId ?? 0;
        var product = context.Definitions.Products.GetValueOrDefault(productId);
        return product is not null && (product.IsTanker || product.IsExtractor || product.DeploymentTarget != 0 ||
            product.PassiveIncome is not null || product.GrantedUnitId is int id && context.Definitions.Products[id].IsTanker);
    }

    /// <summary>Detects lost/exhausted extraction, conversions and other infrastructure changes using permitted snapshots.</summary>
    private static string Infrastructure(EconomyDecisionContext context) => string.Join(';',
        context.Observation.Sources.Where(source => source.ExtractorId != 0).OrderBy(source => source.Id)
            .Select(source => $"s{source.Id}:{source.ExtractorId}:{source.Oil > 0}")) + "|" + string.Join(';',
        context.Observation.Buildings.OrderBy(building => building.Id).Select(building => $"b{building.Id}:{building.Level}"));

    /// <summary>Discards ambiguous evidence instead of rewarding the wrong investment.</summary>
    private void Cancel() { _trial = null; CancelledTrials++; }

    /// <summary>Captures learned and still-pending economic feedback.</summary>
    public JsonElement SaveState() => AiStateJson.Write(new State(Experience.SaveState(), _trial, CancelledTrials));

    /// <summary>Restores feedback without interpreting a partially observed investment as new work.</summary>
    public void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<State>(state);
        if (saved.Cancelled < 0 || saved.Trial is { } trial && (!double.IsFinite(trial.BaselineIncome) ||
            !double.IsFinite(trial.IncomeSum) || trial.StartTick < 0 || trial.Samples < 0)) throw new InvalidDataException("Invalid economic learning state.");
        Experience.RestoreState(saved.Experience);
        _trial = saved.Trial;
        CancelledTrials = saved.Cancelled;
    }

    /// <summary>Defines an accepted tanker purchase and its observable before/after income window.</summary>
    private sealed record Trial(Guid Intent, string Context, int Product, int StartTick, int InitialCount,
        double BaselineIncome, string Infrastructure, int? CompletedTick, double IncomeSum, int Samples);
    /// <summary>Stores the complete per-player economic learning contract.</summary>
    private sealed record State(JsonElement Experience, Trial? Trial, int Cancelled);
}
