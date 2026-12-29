namespace GameAi.EconomyModel;

/// <summary>Read-only building observation, identified independently of its definition.</summary>
public sealed record EconomyBuilding(int Id, int DefinitionId, int Level, int SourceId = 0);

/// <summary>Separate provenance counters for completed units.</summary>
public sealed record EconomyUnitCount(int Initial = 0, int Produced = 0, int Granted = 0, int Lost = 0, int Deployed = 0)
{
    public int Available => Initial + Produced + Granted - Lost - Deployed;
}

/// <summary>Read-only outstanding production observation.</summary>
public sealed record EconomyOrderView(int Id, int ProducerId, int ProductId, int RemainingCount,
    int RemainingCost, long Accumulator, int? UpgradeTargetId, bool Paused);

/// <summary>Detached policy observation; policies cannot modify simulator state.</summary>
public sealed record EconomyObservation(int Tick, long Resources, IReadOnlyList<EconomyBuilding> Buildings,
    IReadOnlyDictionary<int, EconomyUnitCount> Units, IReadOnlyList<EconomyOrderView> Orders,
    IReadOnlyList<EconomySourceObservation> Sources)
{
    /// <summary>Gets observed rates and transport pressure, derived only from player knowledge.</summary>
    public EconomyOperatingMetrics Metrics { get; init; } = new();

    /// <summary>Counts available or produced units, including an optional outstanding queue.</summary>
    public int UnitCount(int id, bool produced = false, bool queued = false) =>
        (Units.TryGetValue(id, out var count) ? produced ? count.Produced : count.Available : 0) +
        (queued ? Orders.Where(o => o.UpgradeTargetId is null && o.ProductId == id).Sum(o => o.RemainingCount) : 0);
}

/// <summary>A command submitted at a policy wake-up; tankers are assigned automatically and need no command.</summary>
public enum EconomyActionKind
{
    Produce, Upgrade, PauseUpgrade, ResumeUpgrade, Wait, Deploy
}

/// <summary>
/// One abstract command; producer and target refer to building instance identifiers.
/// A deployment of an extractor vehicle names its one-based oil source.
/// </summary>
public sealed record EconomyAction(EconomyActionKind Kind, int ProductId = 0, int ProducerId = 0,
    int Quantity = 1, int TargetId = 0, int SourceId = 0);

/// <summary>One isolated decision policy instance is created for each evaluation.</summary>
public interface IEconomyPolicy
{
    /// <summary>Returns a bounded command sequence for the current decision.</summary>
    IEnumerable<EconomyAction> Decide(EconomyObservation state, EconomyDefinitions definitions, EconomyScenario scenario);

    /// <summary>
    /// Whether the policy issues nothing at a decision when, since its previous decision, only the tick, the oil
    /// stocks, the tankers, and the payment progress of running orders have changed, and that previous decision
    /// issued nothing. Payments lower the resources and the remaining costs by the same amount. The simulation then
    /// skips such decisions and calls the policy only after a completion, a deployment, an income payment, or a
    /// decision with commands; the run stays identical, but a policy that records decision ticks sees only these.
    /// </summary>
    bool DecidesOnChangesOnly => false;
}

/// <summary>A timestamped accepted policy command for replay and diagnostics.</summary>
public sealed record EconomyCommand(int Tick, EconomyAction Action, int OrderId);

/// <summary>One completed copy and its model building identifier, when applicable.</summary>
public sealed record EconomyCompletion(int Tick, int OrderId, int ProductId, int? BuildingId);

/// <summary>A sparse resource, unit, and cumulative income history sample.</summary>
public sealed record EconomySample(int Tick, long Resources, int AvailableUnits, int QueuedUnits,
    long TankerIncome, long PassiveIncome)
{
    /// <summary>Gets all resources earned since the start, excluding initial resources.</summary>
    public long TotalIncome => TankerIncome + PassiveIncome;
}

/// <summary>
/// Complete deterministic simulation outcome without an objective or score. <see cref="TankerIncome"/>
/// and <see cref="PassiveIncome"/> sum all resources credited by tanker deliveries and by passive building
/// payments; the initial resources are not included.
/// </summary>
public sealed record EconomyResult(int FinalTick, long Resources,
    long TankerIncome, long PassiveIncome,
    IReadOnlyList<EconomyBuilding> Buildings, IReadOnlyDictionary<int, EconomyUnitCount> Units,
    IReadOnlyList<EconomySample> History, IReadOnlyList<EconomyCommand> Commands,
    long StalledOrderTicks, int EventCount, int SkippedTicks, IReadOnlyList<EconomyCompletion> Completions,
    IReadOnlyList<EconomyOrderView> Orders, IReadOnlyList<EconomySourceObservation> Sources)
{
    /// <summary>Gets all resources credited during the run from tanker deliveries and passive payments.</summary>
    public long TotalIncome => TankerIncome + PassiveIncome;
}
