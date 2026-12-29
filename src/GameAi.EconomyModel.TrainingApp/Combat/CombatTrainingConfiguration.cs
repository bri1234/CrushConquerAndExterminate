using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Combat;

/// <summary>Small registered scenario splits and bounded fitting controls for NN3.</summary>
internal sealed record CombatTrainingConfiguration
{
    public int TrainingSeed { get; init; } = 31415;
    public int TrainingScenarioSeed { get; init; } = 20310101;
    public int ValidationScenarioSeed { get; init; } = 20320101;
    public int FinalScenarioSeed { get; init; } = 20350101;
    public int HiddenUnits { get; init; } = 32;
    public int Epochs { get; init; } = 100;
    public int MaximumTrainingMatches { get; init; } = 256;
    public int MaximumTrainingSeconds { get; init; } = 7200;
    public int TacticalTicks { get; init; } = 2400;
    public int CampTicks { get; init; } = 12000;
    public int OpeningTicks { get; init; } = 96000;
    public bool AdaptiveCurriculum { get; init; }
    public bool ExtendedCurriculum { get; init; }
    public int TrainingPasses { get; init; } = 2;
    public int FinalMapFamily { get; init; } = 2;

    /// <summary>Expands deterministic faction and category combinations before any fitting starts.</summary>
    internal CombatEpisode[] Episodes(int seed, bool openings)
    {
        var episodes = new List<CombatEpisode>();
        int family = seed == TrainingScenarioSeed ? 0 : seed == ValidationScenarioSeed ? 1 : FinalMapFamily;
        foreach (var faction in new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids })
        {
            foreach (string kind in new[] { "attack", "retreat", "defense", "camp" })
                episodes.Add(new(kind, faction, seed + episodes.Count, kind == "camp" ? CampTicks : TacticalTicks, family));
            if (openings) episodes.Add(new("opening", faction, seed + episodes.Count, OpeningTicks, family));
            if (AdaptiveCurriculum)
                foreach (string kind in new[] { "ambush", "mixed", "economic" })
                    episodes.Add(new(kind, faction, seed + episodes.Count, TacticalTicks, family));
            if (ExtendedCurriculum)
                foreach (string kind in new[] { "air", "endgame" })
                    episodes.Add(new(kind, faction, seed + episodes.Count, TacticalTicks, family));
        }
        return episodes.ToArray();
    }

    /// <summary>Rejects overlapping partitions and invalid work limits.</summary>
    internal void Validate()
    {
        if (HiddenUnits is < 1 or > 256 || Epochs < 1 || MaximumTrainingMatches is < 1 or > 256 ||
            TrainingPasses is < 1 or > 2 || FinalMapFamily is < 2 or > 6 ||
            MaximumTrainingSeconds is < 1 or > 7200 || TacticalTicks < 160 || CampTicks < 160 || OpeningTicks < 160 ||
            new[] { TrainingScenarioSeed, ValidationScenarioSeed, FinalScenarioSeed }.Distinct().Count() != 3 ||
            Math.Abs((long)TrainingScenarioSeed - ValidationScenarioSeed) < 100 ||
            Math.Abs((long)TrainingScenarioSeed - FinalScenarioSeed) < 100 || Math.Abs((long)ValidationScenarioSeed - FinalScenarioSeed) < 100)
            throw new ArgumentException("Invalid combat training limits or overlapping scenario seeds.");
    }
}
