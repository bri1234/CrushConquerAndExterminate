namespace GameAi.EconomyModel.Game;

/// <summary>Full headless-game measurements and detached accepted reference demonstrations.</summary>
public sealed record EconomyHeadlessEvaluation(EconomyPolicyEvaluation Evaluation, int Ticks, double Seconds,
    ulong StateHash, ulong LevelHash, int AiFailures, int Extractors, int Tankers, int Buildings, int MaximumBuildingLevel)
{
    /// <summary>Gets income utility relative to the active sustainable-expenditure request.</summary>
    public double IncomeUtility { get; init; }
    /// <summary>Gets weighted completed progress at strategic deadlines.</summary>
    public double DeadlineSatisfaction { get; init; }
    /// <summary>Gets the fraction of time active production was blocked by an empty resource balance.</summary>
    public double ResourceStallFraction { get; init; }
    /// <summary>Gets the fraction of time uncovered goals coexisted with avoidable excess cash.</summary>
    public double IdleCashFraction { get; init; }
    /// <summary>Gets the first authoritative income tick, or null when no delivery occurred.</summary>
    public int? FirstIncomeTick { get; init; }
    /// <summary>Gets actual assets destroyed by scheduled exercises, which may miss an absent target.</summary>
    public int LossesApplied { get; init; }
    /// <summary>Gets actual scripted targets and measured effects after their operational replacement.</summary>
    public IReadOnlyList<EconomyHeadlessLossResult> LossResults { get; init; } = [];
    /// <summary>Gets observed natural depletion and income after restoring a different source.</summary>
    public EconomyHeadlessDepletionResult Depletion { get; init; } = new(null, null, 0, 0);
    /// <summary>Gets original rejected feedback without unstable intent identifiers.</summary>
    public IReadOnlyList<EconomyHeadlessExecutionIssue> ExecutionIssues { get; init; } = [];
    /// <summary>Gets optional detailed samples, excluded from ordinary optimizer rollouts.</summary>
    public IReadOnlyList<EconomyHeadlessTimelineSample> Timeline { get; init; } = [];
    /// <summary>Gets final externally requested goal progress, independently of the bot's selected targets.</summary>
    public IReadOnlyDictionary<string, double> FinalGoalProgress { get; init; } = new Dictionary<string, double>();
}

/// <summary>Preserves the original execution failure separately from aggregate economic scores.</summary>
public sealed record EconomyHeadlessExecutionIssue(int Tick, string Reason);

