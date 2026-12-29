namespace GameAi.EconomyModel;

/// <summary>A detached transition result; the time limit truncates the episode even if demand remains unmet.</summary>
/// <param name="Context">Inputs for the next policy decision, including feedback from this step.</param>
/// <param name="Reward">Change in completed demand fulfillment during this step; queued work earns no reward.</param>
/// <param name="Fulfillment">Mean completed fraction of current goals, between zero and one; empty demand scores one.</param>
/// <param name="IsTruncated">Whether the scenario time limit was reached. Goals do not end an episode early.</param>
/// <param name="Result">Full simulation outcome at the time limit; otherwise null.</param>
/// <param name="Score">Optional objective evaluation at the time limit, separate from the transition reward.</param>
public sealed record EconomyTrainingStep(EconomyDecisionContext Context, double Reward, double Fulfillment,
    bool IsTruncated, EconomyResult? Result = null, EconomyObjectiveScore? Score = null);
