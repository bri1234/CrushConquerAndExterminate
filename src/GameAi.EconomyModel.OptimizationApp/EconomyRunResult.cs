using System.Text.Json;
using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.EconomyModel.OptimizationApp;

/// <summary>Model outcome, normalized build order, step timestamps, and optional objective with its score.</summary>
public sealed record EconomyRunResult(EconomyResult Model, JsonElement Strategy, IReadOnlyList<BuildStepProgress> Steps,
    EconomyObjective? Objective = null, EconomyObjectiveScore? Score = null);
