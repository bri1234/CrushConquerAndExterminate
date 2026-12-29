using GameAi.AiBotNeon.Placement;
namespace GameAi.EconomyModel.TrainingApp.Placement;

/// <summary>Offline matched-information demonstrations favor usable short routes and uncongested space.</summary>
internal static class PlacementTeacher
{
    /// <summary>Selects exclusively from actor features; no privileged engine state enters a label.</summary>
    internal static int Select(IReadOnlyList<PlacementChoice> choices) => Enumerable.Range(0, choices.Count)
        .OrderByDescending(index => Score(choices[index].Features)).First();

    /// <summary>Balances route, congestion, visible exposure, reserve space and clearance.</summary>
    internal static double Score(double[] f) => f[PlacementFeatures.Wait] == 1 ? 0 :
        4 - 2 * f[PlacementFeatures.Travel] - f[PlacementFeatures.Congestion] - 3 * f[PlacementFeatures.Exposure] +
        f[PlacementFeatures.Space] - 4 * f[PlacementFeatures.TankerRoute] - 0.5 * f[PlacementFeatures.NeedsClearance] -
        2 * f[PlacementFeatures.LocalThreatPower] - 2 * f[PlacementFeatures.RouteExposure] - f[PlacementFeatures.RouteDetour];
}
