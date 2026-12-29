using GameAi.BuildOrder;

namespace GameAi.BuildPlanner;

/// <summary>A named, fixed build order and the minimum scenario conditions for selecting it.</summary>
/// <param name="Id">Stable name used for explicit selection.</param>
/// <param name="Strategy">Build order to normalize for the selected scenario.</param>
/// <param name="MinimumTechnologyLevel">Lowest technology limit at which the order is intended to run.</param>
/// <param name="MinimumOilSources">Minimum number of oil sources with remaining oil.</param>
public sealed record StrategyBuildOrderPreset(string Id, BuildOrderStrategy Strategy,
    int MinimumTechnologyLevel = 0, int MinimumOilSources = 0);
