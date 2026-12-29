using GameCoreLib.Headless;

namespace GameAi.EconomyModel.TrainingApp.Exploration;

/// <summary>Measured functional gates and reproducible hashes; raw artifacts stay under ignored training-runs.</summary>
internal sealed record ExplorationResult(ExplorationEpisode Episode, HeadlessMatchResult Match, int? DiscoveryTick,
    bool Eliminated, bool Depleted, bool HadIncome, int? RestoredIncomeTick, int AppliedLosses, int ScoutLosses,
    int? RecoveryTicks, int Rejections, int EconomyRejections, int CombatRejections, bool OwnershipConflict, int DeliveredOil, Guid[] SelectedSources,
    IReadOnlyDictionary<string, int> Actions, string Decisions, string? Diagnostic, bool Passed)
{
    /// <summary>Counts completed feedback separately from the recovery objective.</summary>
    public int RallyOutcomes { get; init; }
    public int CombatOutcomes { get; init; }
    public int EconomicOutcomes { get; init; }
    public int CancelledEconomicTrials { get; init; }
    public int UrgentEvaluations { get; init; }
}
