using GameAi.BuildOrder;

namespace GameAi.BuildPlanner;

/// <summary>The selected preset and its normalized build order.</summary>
/// <param name="PresetId">Stable name of the selected preset.</param>
/// <param name="Strategy">Build order ready for a build-order interpreter.</param>
public sealed record StrategyBuildPlan(string PresetId, BuildOrderStrategy Strategy);
