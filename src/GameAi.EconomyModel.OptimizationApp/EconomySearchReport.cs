using System.Text.Json;
using GameAi.EconomyModel;

namespace GameAi.EconomyModel.OptimizationApp;

/// <summary>Faction, score and normalized best build order, with the course and completion state of the search.</summary>
public sealed record EconomySearchReport(string Faction, EconomyObjectiveScore Score, JsonElement Strategy, IReadOnlyList<BuildOrderSearchProgress> History,
    int Evaluations, int CacheHits, bool IsPartial = false);
