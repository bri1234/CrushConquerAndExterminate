namespace GameAi.EconomyModel.Game;

/// <summary>A sampled authoritative economic timeline for inspecting throughput, recovery and overinvestment.</summary>
public sealed record EconomyHeadlessTimelineSample(int Tick, double Fulfillment, long Resources, long EarnedResources,
    int Extractors, int Tankers, int Buildings, int QueuedCopies, int PhaseTick)
{
    /// <summary>Gets optional per-goal completed progress for detailed recovery and technology analysis.</summary>
    public IReadOnlyDictionary<string, double> GoalProgress { get; init; } = new Dictionary<string, double>();
}
