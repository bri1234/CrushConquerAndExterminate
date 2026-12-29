using System.Text.Json;
using GameAi.BuildOrder;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Model run of the best build order in one scenario, with the start and completion of every step.</summary>
internal sealed record ScenarioRun(string Name, EconomyResult Model, IReadOnlyList<BuildStepProgress> Steps);

/// <summary>
/// Search result: the faction and configuration it ran with, the best build order as file text
/// and tokens, and scenario runs when the search completed without cancellation.
/// </summary>
internal sealed record SearchOutcome(GameSpriteFaction Faction, EconomySearchConfiguration Configuration, BuildOrderSearchResult Result, string StrategyJson,
    IReadOnlyList<string> StepTokens, IReadOnlyList<string> SustainTokens, IReadOnlyList<ScenarioRun> Runs, bool IsPartial = false)
{
    /// <summary>Creates the saved report: scores, history, and the best build order.</summary>
    public EconomySearchReport CreateReport() => new(Faction.ToString(), Result.Score, JsonDocument.Parse(StrategyJson).RootElement,
        Result.History, Result.Evaluations, Result.CacheHits, IsPartial);
}
