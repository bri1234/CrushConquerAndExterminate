using GameCoreLib.Headless;

namespace GameAi.EconomyModel.TrainingApp.Composition;

/// <summary>Actual production and selected plans at a scenario boundary.</summary>
internal sealed record CompositionSample(int Tick, string? Action, int BasicTarget, int SecondaryTarget, int VehicleTarget,
    int Basic, int Secondary, int Vehicles, long Resources, double Income, double Threat, int RecentLosses);

/// <summary>Measured NN4 gates; raw traces and failures remain local run artifacts.</summary>
internal sealed record CompositionResult(CompositionEpisode Episode, HeadlessMatchResult Match,
    CompositionSample BeforeChange, CompositionSample BeforeLoss, CompositionSample Final, int AppliedLosses,
    int Rejections, bool DuplicateProduction, string Decisions, IReadOnlyList<CompositionSample> Samples, bool Passed);
