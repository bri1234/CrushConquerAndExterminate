using GameAi.BuildOrder;

namespace GameAi.EconomyModel;

/// <summary>
/// State of a build-order search after one generation; generation zero rates the start strategies. Mean
/// and worst describe the surviving population, whose fulfillment and value are averaged separately.
/// Diversity is the mean edit distance of the other remnants' step lists to the best one, and restarts
/// counts the soft restarts so far.
/// </summary>
public sealed record BuildOrderSearchProgress(int Generation, EconomyObjectiveScore Best, EconomyObjectiveScore Mean, EconomyObjectiveScore Worst,
    double Diversity, int Restarts, int Evaluations, int CacheHits);

/// <summary>Best fully rated strategy available at a checkpoint during the search.</summary>
public sealed record BuildOrderSearchCheckpoint(BuildOrderStrategy Strategy, EconomyObjectiveScore Score, int Evaluations, int CacheHits);

/// <summary>
/// Outcome of a build-order search: the best normalized strategy after the final local optimization,
/// its score, the course of the generations and the numbers of simulated and cached ratings.
/// </summary>
public sealed record BuildOrderSearchResult(BuildOrderStrategy Strategy, EconomyObjectiveScore Score,
    IReadOnlyList<BuildOrderSearchProgress> History, int Evaluations, int CacheHits);
