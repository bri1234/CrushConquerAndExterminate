using GameAi.EconomyModel.Game;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Controls reproducible headless economic cases and CPU learning without installation assets.</summary>
internal sealed record HeadlessTrainingConfiguration
{
    public int ScenarioSeed { get; init; } = 20261009;

    /// <summary>Optionally replaces only the final seed stream after an earlier final partition has been inspected.</summary>
    public int? FinalScenarioSeed { get; init; }
    public int TrainingPerFaction { get; init; } = 7;

    /// <summary>Optionally sets a total training count, distributed as evenly as possible across factions.</summary>
    public int? TrainingEpisodeCount { get; init; }

    public int EvaluationPerFaction { get; init; } = 7;
    public int ValidationPerFaction { get; init; } = 7;

    /// <summary>Uses sustained demand, mixed production, saving and loss exercises instead of the archived infantry-only suite.</summary>
    public bool UseCurriculum { get; init; } = true;
    /// <summary>Adds the twelve NN1 exercises, including guaranteed depletion and infrastructure replacement.</summary>
    public bool UseRecoveryCurriculum { get; init; }
    public int MaximumTicks { get; init; } = 12000;
    public int DecisionIntervalTicks { get; init; } = 40;
    public EconomyNetworkTrainingSettings Training { get; init; } = new()
    {
        HiddenUnits = 64, Generations = 6, Population = 6, Workers = 4,
    };

    /// <summary>Gets optional explicit curriculum cases; all three partitions must be supplied together.</summary>
    public EconomyHeadlessEpisode[]? TrainingEpisodes { get; init; }
    /// <summary>Gets explicit checkpoint-selection cases.</summary>
    public EconomyHeadlessEpisode[]? ValidationEpisodes { get; init; }
    /// <summary>Gets explicit untouched final-test cases.</summary>
    public EconomyHeadlessEpisode[]? TestEpisodes { get; init; }

    /// <summary>Generates disjoint deterministic seed streams and distributes cases across all three factions.</summary>
    public (EconomyHeadlessEpisode[] Training, EconomyHeadlessEpisode[] Validation, EconomyHeadlessEpisode[] Evaluation) Episodes()
    {
        Training.Validate();
        if (TrainingPerFaction is < 1 or > 100 || EvaluationPerFaction is < 1 or > 100 || ValidationPerFaction is < 1 or > 100 ||
            TrainingEpisodeCount is < 3 or > 300 ||
            MaximumTicks < 1000 || DecisionIntervalTicks is < 1 or > 200)
        {
            throw new ArgumentException("Invalid headless scenario settings.");
        }
        var training = TrainingEpisodes ?? Create(TrainingPerFaction, 0, TrainingEpisodeCount);
        var validation = ValidationEpisodes ?? Create(ValidationPerFaction, 1);
        var test = TestEpisodes ?? Create(EvaluationPerFaction, 2);
        bool explicitCases = TrainingEpisodes is not null || ValidationEpisodes is not null || TestEpisodes is not null;
        if (explicitCases && (TrainingEpisodes is null || ValidationEpisodes is null || TestEpisodes is null) ||
            training.Length == 0 || validation.Length == 0 || test.Length == 0)
        {
            throw new ArgumentException("Supply nonempty training, validation and test cases together.");
        }
        var all = training.Concat(validation).Concat(test).ToArray();
        foreach (var episode in all)
        {
            if (episode is null)
            {
                throw new ArgumentException("Scenario partitions must not contain null entries.");
            }
            episode.Validate();
        }
        if (all.Select(episode => episode.Name).Distinct(StringComparer.Ordinal).Count() != all.Length ||
            all.Select(episode => episode.Seed).Distinct().Count() != all.Length ||
            training.Select(episode => episode.MapFamily).Intersect(validation.Select(episode => episode.MapFamily)).Any() ||
            training.Concat(validation).Select(episode => episode.MapFamily).Intersect(test.Select(episode => episode.MapFamily)).Any())
        {
            throw new ArgumentException("Scenario partitions require disjoint names and seeds.");
        }
        if (validation.Concat(test).Any(episode => !training.Any(learned => learned.Faction == episode.Faction)))
        {
            throw new ArgumentException("Every evaluated faction needs training cases.");
        }
        return (training, validation, test);
    }

    /// <summary>Varies opening budget, demand, oil distance, terrain and starting side without future policy inputs.</summary>
    private EconomyHeadlessEpisode[] Create(int count, int partition, int? totalCount = null)
    {
        var episodes = new List<EconomyHeadlessEpisode>();
        var factions = new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids };
        for (int faction = 0; faction < factions.Length; faction++)
        {
            int factionCount = totalCount is int total
                ? total / factions.Length + (faction < total % factions.Length ? 1 : 0)
                : count;

            for (int index = 0; index < factionCount; index++)
            {
                int scenarioSeed = partition == 2 ? FinalScenarioSeed ?? ScenarioSeed : ScenarioSeed;
                int seed = checked(scenarioSeed + faction * 1000 + index * 2 + partition * 1000000);
                var random = new Random(seed);
                string split = partition == 0 ? "training" : partition == 1 ? "validation" : "final-test";
                var episode = new EconomyHeadlessEpisode($"{split}-{factions[faction]}-{index + 1}",
                    factions[faction], seed, random.Next(3000, 8001), random.Next(40, 101),
                    UseCurriculum ? Math.Max(1000, MaximumTicks / 4 * (2 + index % 3)) : MaximumTicks,
                    DecisionIntervalTicks, random.Next(8, 13), random.Next(2) == 1, random.Next(2) == 1,
                    index % 2 == 0 ? HeadlessStartingForce.DeployedBase : HeadlessStartingForce.Standard)
                {
                    MapFamily = partition,
                };
                episodes.Add(UseRecoveryCurriculum ? EconomyHeadlessRecoveryCurriculum.Configure(episode with
                {
                    Resources = index % EconomyHeadlessRecoveryCurriculum.CaseCount is 3 or 5 ? episode.Resources : 22000,
                    UnitTarget = 48,
                    MaximumTicks = index % EconomyHeadlessRecoveryCurriculum.CaseCount == 0 ? MaximumTicks / 2 : MaximumTicks,
                }, index % EconomyHeadlessRecoveryCurriculum.CaseCount) :
                    UseCurriculum ? EconomyHeadlessCurriculum.Configure(episode, index % 7) : episode);
            }
        }
        return episodes.ToArray();
    }
}
