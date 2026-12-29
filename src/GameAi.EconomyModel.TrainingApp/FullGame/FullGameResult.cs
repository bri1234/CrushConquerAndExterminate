using GameCoreLib.Headless;

namespace GameAi.EconomyModel.TrainingApp.FullGame;

/// <summary>Separates terminal outcomes, external survival success, time limits and execution failures.</summary>
internal enum FullGameOutcome { Failure, Defeat, Timeout, Draw, Survived, Victory }

/// <summary>One exact-bundle rollout with useful effects and functional gates, rather than request-count rewards.</summary>
internal sealed record FullGameResult(FullGameEpisode Episode, string BundleId, HeadlessMatchResult Match,
    FullGameOutcome Outcome, bool Functional, int? OpeningTick, int? FirstIncomeTick, long? Income,
    int? ProducedCombatUnits, int? EconomicActions, int? CombatCommands, int Rejections, bool OwnershipConflict,
    int RaidUnits, int ResponsesUnderAttack, double EnemyDamage, int? SurvivingCombatUnits,
    IReadOnlyDictionary<string, int> Actions, string Decisions, string? Diagnostic)
{
    /// <summary>Identifies the paired evaluation mode.</summary>
    public bool OnlineLearning { get; init; }
    /// <summary>Ticks from the first observed home threat to the first selected defensive response.</summary>
    public int? FirstResponseTicks { get; init; }
    /// <summary>Reports completed adaptation evidence separately from combat commands or economic requests.</summary>
    public int RallyOutcomes { get; init; }
    public int CombatOutcomes { get; init; }
    public int EconomicOutcomes { get; init; }
    public int CancelledEconomicTrials { get; init; }
    public int UrgentEvaluations { get; init; }
    /// <summary>Counts funded military production opportunities declined by the economy network.</summary>
    public int FundedIdleDecisions { get; init; }
    /// <summary>Counts economic decisions so idle rates remain comparable across match durations.</summary>
    public int ProductionDecisions { get; init; }
    /// <summary>Periodic completed-effect samples distinguish active contests from idle timeouts.</summary>
    public IReadOnlyList<FullGameProgress> Progress { get; init; } = [];

    /// <summary>Reports actual post-depletion delivery separately from total match income.</summary>
    public int? RestoredIncomeTick { get; init; }
    public int? DeliveredRecoveryOil { get; init; }

    /// <summary>Retains rejected intent reasons so destruction under attack can be distinguished from executor defects.</summary>
    public IReadOnlyList<FullGameRejection> EconomicFailures { get; init; } = [];

    /// <summary>Bounds shaping below one outcome step; no reward for requests, resources, rebuilds or repeated scouting.</summary>
    internal double Shaping(int maximumTicks)
    {
        var own = Match.Players.Single(player => player.PlayerId == 1);
        return Math.Clamp(EnemyDamage, 0, 1) * 0.4 + Math.Min(SurvivingCombatUnits ?? 0, 12) / 12.0 * 0.2
            - Math.Min(own.Losses, 24) / 24.0 * 0.2
            - (Outcome == FullGameOutcome.Victory ? Match.CompletedTicks / (double)maximumTicks * 0.1 : 0.1);
    }

    /// <summary>Ranks external outcomes first across a fixed scenario set; failed functional gates cannot win selection.</summary>
    internal static double Fitness(IReadOnlyList<FullGameResult> results, int maximumTicks)
    {
        if (results.Count == 0) throw new ArgumentException("A full-game evaluation cannot be empty.");
        double outcomes = results.Sum(result => result.Outcome switch
        {
            FullGameOutcome.Failure => -4, FullGameOutcome.Defeat => -2, FullGameOutcome.Timeout => -1,
            FullGameOutcome.Draw => 0, FullGameOutcome.Survived => 1, FullGameOutcome.Victory => 2, _ => throw new InvalidOperationException(),
        });
        return (results.All(result => result.Functional) ? 0 : -1000000) + outcomes * 1000 + results.Average(result => result.Shaping(maximumTicks));
    }
}

/// <summary>Observed production and combat effects at a fixed diagnostic interval; never a policy input.</summary>
internal sealed record FullGameProgress(int Tick, long Income, int Produced, int Kills, int Losses, int CombatCommands);

/// <summary>One reported economic rejection, retaining its original diagnostic message.</summary>
internal sealed record FullGameRejection(int Tick, Guid Intent, string? Reason);
