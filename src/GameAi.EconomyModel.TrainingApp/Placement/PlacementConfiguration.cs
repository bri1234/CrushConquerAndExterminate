using GameCoreLib.SpriteFiles;
namespace GameAi.EconomyModel.TrainingApp.Placement;

/// <summary>Registers disjoint actual mobile openings and the single NN6 optimization ceiling.</summary>
internal sealed record PlacementConfiguration
{
    public int Seed { get; init; } = 6262;
    public int TrainingSeed { get; init; } = 20600101;
    public int ValidationSeed { get; init; } = 20610101;
    public int FinalSeed { get; init; } = 20630101;
    public int ValidationMapFamily { get; init; } = 1;
    public int FinalMapFamily { get; init; } = 3;
    public int HiddenUnits { get; init; } = 24;
    public int Epochs { get; init; } = 120;
    public int MaximumMatches { get; init; } = 256;
    public int MaximumSeconds { get; init; } = 7200;
    public int MaximumTicks { get; init; } = 22000;
    public int InitialResources { get; init; } = 26000;

    /// <summary>Rejects overlapping partitions and unbounded runs before simulation.</summary>
    internal void Validate()
    {
        if (ValidationMapFamily is < 1 or > 10 || FinalMapFamily is < 1 or > 10 || FinalMapFamily == ValidationMapFamily || HiddenUnits is < 1 or > 256 || Epochs is < 1 or > 1000 || MaximumMatches is < 1 or > 256 ||
            MaximumSeconds is < 1 or > 7200 || MaximumTicks is < 1000 or > 60000 || InitialResources < 0 ||
            Math.Abs((long)TrainingSeed - ValidationSeed) < 100 || Math.Abs((long)TrainingSeed - FinalSeed) < 100 ||
            Math.Abs((long)ValidationSeed - FinalSeed) < 100) throw new ArgumentException("Invalid NN6 registration.");
    }

    /// <summary>Covers every faction, start assignment and fog setting on a separate map family.</summary>
    internal PlacementEpisode[] Episodes(int seed, int family) =>
        new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids }
            .SelectMany(faction => Enumerable.Range(0, 4).Select(index =>
                new PlacementEpisode(faction, seed + (int)faction * 10 + index, family, index % 2 == 1, index >= 2))).ToArray();
}

/// <summary>One registered initial world; no scenario schedule is exposed to the actor.</summary>
internal sealed record PlacementEpisode(GameSpriteFaction Faction, int Seed, int MapFamily, bool Swapped, bool Fog);
