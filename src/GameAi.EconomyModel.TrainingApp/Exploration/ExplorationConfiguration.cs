using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Exploration;

/// <summary>Registers disjoint maps/seeds and a single bounded NN5 optimization budget.</summary>
internal sealed record ExplorationConfiguration
{
    public int Seed { get; init; } = 5252;
    public int TrainingSeed { get; init; } = 20500101;
    public int ValidationSeed { get; init; } = 20510101;
    public int FinalSeed { get; init; } = 20520101;
    public int HiddenUnits { get; init; } = 32;
    public int Epochs { get; init; } = 120;
    public int MaximumMatches { get; init; } = 256;
    public int MaximumSeconds { get; init; } = 7200;
    public int MaximumTicks { get; init; } = 40000;
    public int InitialResources { get; init; } = 22000;
    public int ChangeTick { get; init; } = 6000;

    /// <summary>Rejects overlapping partitions and unbounded work before experiments start.</summary>
    internal void Validate()
    {
        if (HiddenUnits is < 1 or > 256 || Epochs is < 1 or > 1000 || MaximumMatches is < 1 or > 256 ||
            MaximumSeconds is < 1 or > 7200 || MaximumTicks is < 1000 or > 100000 || InitialResources < 0 ||
            ChangeTick < 1000 || ChangeTick >= MaximumTicks || Math.Abs((long)TrainingSeed - ValidationSeed) < 100 ||
            Math.Abs((long)TrainingSeed - FinalSeed) < 100 || Math.Abs((long)ValidationSeed - FinalSeed) < 100)
            throw new ArgumentException("Invalid NN5 registration.");
    }

    /// <summary>Covers three factions, both starts, forced depletion and scout replacement.</summary>
    internal ExplorationEpisode[] Episodes(int seed, int family) =>
        new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids }
            .SelectMany(faction => new[] { "search", "swapped", "depletion", "scout-loss" }.Select((kind, index) =>
                new ExplorationEpisode(kind, faction, seed + (int)faction * 10 + index, family))).ToArray();
}

/// <summary>One registered spatial exercise, independent of actor observations.</summary>
internal sealed record ExplorationEpisode(string Kind, GameSpriteFaction Faction, int Seed, int MapFamily);
