using GameAi.EconomyModel.Game;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Reproducible strategic exercises with external tasks and three independent selection partitions.</summary>
internal sealed record StrategyTrainingConfiguration
{
    public int ScenarioSeed { get; init; } = 20261011;
    /// <summary>Replaces an inspected final seed stream without changing training and validation seeds.</summary>
    public int? FinalScenarioSeed { get; init; }
    /// <summary>Funds explicit mixed-army capability exercises; scarcity remains a separate category.</summary>
    public bool FundCapabilityExercises { get; init; }
    public int CasesPerFaction { get; init; } = 8;
    public int MaximumTicks { get; init; } = 24000;
    public int DecisionIntervalTicks { get; init; } = 40;
    /// <summary>Bounds optimization rollouts, including demonstrations and validation selection.</summary>
    public int MaximumTrainingMatches { get; init; } = 256;
    /// <summary>Bounds offline training time; required final evaluation has a separate lifecycle.</summary>
    public int MaximumTrainingSeconds { get; init; } = 7200;
    /// <summary>Caps distinct imitation examples per strategy before balancing represented strategies.</summary>
    public int MaximumSamplesPerStrategy { get; init; } = 128;
    /// <summary>Gets fixed screening thresholds; final tests only report them and never select weights.</summary>
    public StrategyAcceptanceSettings Acceptance { get; init; } = new();
    public EconomyNetworkTrainingSettings Training { get; init; } = new()
    {
        HiddenUnits = 32, Epochs = 60, Generations = 1, Population = 4, Workers = 4,
    };
    public EconomyHeadlessEpisode[]? TrainingEpisodes { get; init; }
    public EconomyHeadlessEpisode[]? ValidationEpisodes { get; init; }
    public EconomyHeadlessEpisode[]? TestEpisodes { get; init; }

    /// <summary>Validates goals and requires disjoint episode names and seeds before running any games.</summary>
    internal (EconomyHeadlessEpisode[] Training, EconomyHeadlessEpisode[] Validation, EconomyHeadlessEpisode[] Test) Episodes()
    {
        ArgumentNullException.ThrowIfNull(Training);
        ArgumentNullException.ThrowIfNull(Acceptance);
        Training.Validate();
        ArgumentOutOfRangeException.ThrowIfLessThan(MaximumTrainingMatches, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaximumTrainingSeconds, 1);
        Acceptance.Validate();
        if (CasesPerFaction is < 1 or > 100 || MaximumTicks is < 1000 or > 1000000 || DecisionIntervalTicks is < 1 or > 200)
        {
            throw new ArgumentException("Invalid strategy scenario settings.");
        }
        if (MaximumSamplesPerStrategy is < 1 or > 10000)
        {
            throw new ArgumentOutOfRangeException(nameof(MaximumSamplesPerStrategy));
        }
        bool custom = TrainingEpisodes is not null || ValidationEpisodes is not null || TestEpisodes is not null;
        if (custom && (TrainingEpisodes is null || ValidationEpisodes is null || TestEpisodes is null))
        {
            throw new ArgumentException("Provide all three strategy scenario partitions together.");
        }
        var training = TrainingEpisodes ?? Create(0);
        var validation = ValidationEpisodes ?? Create(1);
        var test = TestEpisodes ?? Create(2);
        if (training.Length == 0 || validation.Length == 0 || test.Length == 0)
        {
            throw new ArgumentException("Strategy partitions must not be empty.");
        }
        var all = training.Concat(validation).Concat(test).ToArray();
        foreach (var episode in all)
        {
            if (episode is null)
            {
                throw new ArgumentException("Strategy episodes must not contain null entries.");
            }
            episode.Validate();
            if (episode.DemandPhases.Count > 0 && episode.DemandPhases.Any(phase => !phase.Goals.Any(goal => goal.Target > 0)))
            {
                throw new ArgumentException("Strategy assessment requires externally fixed nonempty tasks.");
            }
        }
        if (all.Select(episode => episode.Name).Distinct(StringComparer.Ordinal).Count() != all.Length ||
            all.Select(episode => episode.Seed).Distinct().Count() != all.Length ||
            training.Select(episode => episode.MapFamily).Intersect(validation.Concat(test).Select(episode => episode.MapFamily)).Any() ||
            validation.Select(episode => episode.MapFamily).Intersect(test.Select(episode => episode.MapFamily)).Any() ||
            validation.Concat(test).Any(episode => !training.Any(example => example.Faction == episode.Faction)))
        {
            throw new ArgumentException("Strategy partitions require distinct names/seeds, disjoint map families and training coverage of evaluated factions.");
        }
        return (training, validation, test);
    }

    /// <summary>Varies budget, routes, starting side and infrastructure losses; phases are scoring tasks only.</summary>
    private EconomyHeadlessEpisode[] Create(int partition)
    {
        var result = new List<EconomyHeadlessEpisode>();
        GameSpriteFaction[] factions = [GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids];
        for (int faction = 0; faction < factions.Length; faction++)
        {
            for (int index = 0; index < CasesPerFaction; index++)
            {
                int seed = checked((partition == 2 ? FinalScenarioSeed ?? ScenarioSeed : ScenarioSeed) + partition * 1000000 + faction * 1000 + index * 2);
                var random = new Random(seed);
                string split = partition == 0 ? "training" : partition == 1 ? "validation" : "final-test";
                int category = index % StrategyCurriculum.Categories.Count;
                // Recovery exercises require enough funds to replace the only income converter after its loss.
                int budget = category is 2 or 3 or 4 or 5 or 6 ? random.Next(14000, 20001) : random.Next(4000, 8001);
                if (category == 6) budget = random.Next(40000, 44001);
                if (FundCapabilityExercises && category == 3) budget = random.Next(22000, 26001);
                var episode = new EconomyHeadlessEpisode($"strategy-{split}-{factions[faction]}-{index + 1}", factions[faction], seed,
                    budget, 16, category == 0 ? Math.Max(1000, MaximumTicks / 2) : MaximumTicks,
                    DecisionIntervalTicks, random.Next(8, 13), ReverseStart: random.Next(2) == 1,
                    StartingForce: index % 2 == 0 ? HeadlessStartingForce.DeployedBase : HeadlessStartingForce.Standard)
                {
                    MapFamily = partition,
                };
                result.Add(StrategyCurriculum.Configure(episode, category));
            }
        }
        return result.ToArray();
    }
}
