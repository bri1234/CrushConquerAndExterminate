using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Composition;

/// <summary>Registers disjoint real-engine NN4 exercises and the original bounded optimization budget.</summary>
internal sealed record CompositionConfiguration
{
    public int Seed { get; init; } = 4242;
    public int TrainingSeed { get; init; } = 20400101;
    public int ValidationSeed { get; init; } = 20410101;
    public int FinalSeed { get; init; } = 20420101;
    public int HiddenUnits { get; init; } = 32;
    public int Epochs { get; init; } = 120;
    public int MaximumMatches { get; init; } = 256;
    public int MaximumSeconds { get; init; } = 7200;
    public int MaximumTicks { get; init; } = 32000;
    public int InitialResources { get; init; } = 14000;
    public int FundingIncrease { get; init; } = 30000;
    public int ChangeTick { get; init; } = 10000;
    public int LossTick { get; init; } = 20000;

    /// <summary>Rejects overlapping splits or unbounded work before any simulation starts.</summary>
    internal void Validate()
    {
        if (HiddenUnits is < 1 or > 256 || Epochs < 1 || MaximumMatches is < 1 or > 256 || MaximumSeconds is < 1 or > 7200 ||
            InitialResources < 0 || FundingIncrease < 0 || ChangeTick < 1000 || LossTick <= ChangeTick || MaximumTicks <= LossTick ||
            Math.Abs((long)TrainingSeed - ValidationSeed) < 100 || Math.Abs((long)TrainingSeed - FinalSeed) < 100 ||
            Math.Abs((long)ValidationSeed - FinalSeed) < 100) throw new ArgumentException("Invalid NN4 scenario registration.");
    }

    /// <summary>Expands every faction and each scripted funding, threat or loss category into a distinct map split.</summary>
    internal CompositionEpisode[] Episodes(int seed, int family) =>
        new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids }
            .SelectMany(faction => new[] { "infantry", "vehicles", "switch", "scarcity" }.Select((kind, index) =>
                new CompositionEpisode(kind, faction, seed + (int)faction * 10 + index, family))).ToArray();
}

/// <summary>One registered map, faction and intervention category.</summary>
internal sealed record CompositionEpisode(string Kind, GameSpriteFaction Faction, int Seed, int MapFamily);
