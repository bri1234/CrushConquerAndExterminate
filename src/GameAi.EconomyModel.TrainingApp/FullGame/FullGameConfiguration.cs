using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.FullGame;

/// <summary>Registers one bounded alternating search and disjoint full-game partitions before execution.</summary>
internal sealed record FullGameConfiguration
{
    public int Seed { get; init; } = 7272;
    public int TrainingSeed { get; init; } = 20700101;
    public int ValidationSeed { get; init; } = 20710101;
    public int FinalSeed { get; init; } = 20730101;
    public int FinalMapFamily { get; init; } = 3;
    public int ValidationMapFamily { get; init; } = 1;
    public int MaximumMatches { get; init; } = 256;
    public int MaximumSeconds { get; init; } = 7200;
    public int MaximumTicks { get; init; } = 40000;
    public int ContestTicks { get; init; } = 24000;
    public int RaidTick { get; init; } = 6000;
    public int InitialResources { get; init; } = 26000;
    public double MutationScale { get; init; } = 0.015;
    /// <summary>Controls all match-local corrections while keeping model weights and scenario seeds fixed.</summary>
    public bool OnlineLearning { get; init; } = true;

    /// <summary>Rejects overlapping identities and any attempt to silently renew the shared budget.</summary>
    internal void Validate()
    {
        if (MaximumMatches is < 1 or > 256 || MaximumSeconds is < 1 or > 7200 ||
            MaximumTicks is < 10000 or > 100000 || ContestTicks < 10000 || ContestTicks > MaximumTicks || FinalMapFamily is < 2 or > 6 ||
            ValidationMapFamily < 1 || ValidationMapFamily >= FinalMapFamily ||
            RaidTick < 1000 || RaidTick >= ContestTicks || InitialResources < 0 ||
            !double.IsFinite(MutationScale) || MutationScale is <= 0 or > 1 ||
            new[] { TrainingSeed, ValidationSeed, FinalSeed }.Any(seed => seed < 0 || seed > int.MaxValue - 100) ||
            Math.Abs((long)TrainingSeed - ValidationSeed) < 100 || Math.Abs((long)TrainingSeed - FinalSeed) < 100 ||
            Math.Abs((long)ValidationSeed - FinalSeed) < 100)
            throw new ArgumentException("Invalid NN7 registration.");
    }

    /// <summary>Uses all factions and opponents; evaluation additionally retains actual depletion recovery.</summary>
    internal FullGameEpisode[] Episodes(string split)
    {
        int family = split switch { "training" => 0, "validation" => ValidationMapFamily, "final-test" => FinalMapFamily, _ => throw new ArgumentException("Invalid partition.") };
        int seed = split == "training" ? TrainingSeed : split == "validation" ? ValidationSeed : FinalSeed;
        string[] opponents = family == 0 ? ["passive", "raid", "argon"] : ["passive", "raid", "argon", "recovery"];
        return new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids }
            .SelectMany((faction, index) => opponents.Select((opponent, opponentIndex) =>
                new FullGameEpisode(opponent, faction, seed + index * 10 + opponentIndex, family,
                    opponent != "recovery" && (index + family) % 2 == 1,
                    opponent == "recovery" || (opponentIndex + family) % 2 == 1))).ToArray();
    }
}

/// <summary>External scenario identity; seeds, objectives and intervention schedules never enter actor features.</summary>
internal sealed record FullGameEpisode(string Opponent, GameSpriteFaction Faction, int Seed, int MapFamily, bool Swapped, bool Fog);
