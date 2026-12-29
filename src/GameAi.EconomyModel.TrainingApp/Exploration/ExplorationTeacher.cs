using GameAi.AiBotNeon.Exploration;

namespace GameAi.EconomyModel.TrainingApp.Exploration;

/// <summary>Labels permitted candidate features offline; never sees the scenario schedule or hidden enemies.</summary>
internal static class ExplorationTeacher
{
    /// <summary>Demonstrates information gathering, contact verification and depletion recovery with travel/risk costs.</summary>
    internal static int Select(IReadOnlyList<ExplorationChoice> choices) => Enumerable.Range(0, choices.Count)
        .MaxBy(index => Score(choices[index]));

    /// <summary>Provides an imitation preference, never a runtime fallback.</summary>
    private static double Score(ExplorationChoice choice)
    {
        var f = choice.Features;
        if (choice.Action == ExplorationAction.Wait) return f[ExplorationFeatures.IsExpansion] == 1 && f[ExplorationFeatures.NeedsIncome] == 0 ? 4 : 0;
        if (f[ExplorationFeatures.IsExpansion] == 1) return 1 + 4 * f[ExplorationFeatures.NeedsIncome] + f[ExplorationFeatures.OilStock] + 0.4 * f[ExplorationFeatures.Continuation] - 2 * f[ExplorationFeatures.TravelCost] - 3 * f[ExplorationFeatures.ObservedRisk];
        return 2 + 5 * f[ExplorationFeatures.ObserveSource] + 3 * f[ExplorationFeatures.Information] + 0.4 * f[ExplorationFeatures.Staleness] + 6 * f[ExplorationFeatures.KnownContact] + 4 * f[ExplorationFeatures.KnownContact] * f[ExplorationFeatures.GroupSize] + 0.25 * f[ExplorationFeatures.Continuation] - 3 * f[ExplorationFeatures.TravelCost] - 4 * f[ExplorationFeatures.ObservedRisk] - 0.5 * f[ExplorationFeatures.Engaged];
    }
}
