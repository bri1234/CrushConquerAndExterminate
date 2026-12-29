using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Reproducible pilot scenario variation and CPU training controls.</summary>
public sealed record TrainingConfiguration
{
    public int ScenarioSeed { get; init; } = 2718;
    public int TrainingPerFaction { get; init; } = 4;
    public int EvaluationPerFaction { get; init; } = 2;
    public int MaximumTicks { get; init; } = 24000;
    public int DecisionIntervalTicks { get; init; } = 40;
    public EconomyNetworkTrainingSettings Training { get; init; } = new();

    /// <summary>Checks dimensions before constructing episodes or creating output files.</summary>
    public void Validate()
    {
        if (TrainingPerFaction < 1 || EvaluationPerFaction < 1 || MaximumTicks < 1 ||
            DecisionIntervalTicks < 1 || DecisionIntervalTicks > MaximumTicks || Training is null)
        {
            throw new ArgumentException("Invalid episode configuration.");
        }
        Training.Validate();
    }

    /// <summary>Generates disjoint train/test initial-resource values and independent seeded variations for all factions.</summary>
    public (EconomyLearningEpisode[] Training, EconomyLearningEpisode[] Evaluation) Episodes()
    {
        Validate();
        return (Create(TrainingPerFaction, evaluation: false), Create(EvaluationPerFaction, evaluation: true));
    }

    /// <summary>Varies budgets, demand, source stocks, travel, reserves, urgency and expansion permissions.</summary>
    private EconomyLearningEpisode[] Create(int count, bool evaluation)
    {
        var random = new Random(unchecked(ScenarioSeed + (evaluation ? 104729 : 0)));
        var episodes = new List<EconomyLearningEpisode>();
        foreach (var faction in new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids })
        {
            var definitions = GameEconomyDefinitions.Capture(faction);
            for (int i = 0; i < count; i++)
            {
                // Parity makes train/test starts disjoint even if random choices happen to coincide.
                int resources = random.Next(1250, 4001) * 2 + (evaluation ? 1 : 0);
                int units = random.Next(35, 101);
                int sourceCount = random.Next(1, 4);
                var sources = Enumerable.Range(0, sourceCount).Select(_ => new EconomyOilSource(random.Next(5000, 50001), random.Next(20, 241))).ToArray();
                var goalId = new Guid(1, (short)faction, (short)i, new byte[8]);
                var priority = i % 3 == 1 ? EconomyGoalPriority.Urgent : EconomyGoalPriority.Normal;
                var demand = new EconomyDemand([new EconomyUnitGoal(goalId, definitions.Roles[BuildOrderRoles.InfantryType1], units,
                    priority, i % 2 == 0 ? MaximumTicks / 2 : null)]);
                string name = $"{(evaluation ? "held-out" : "training")}-{faction}-{i + 1}";
                var scenario = new EconomyScenario
                {
                    Name = name, InitialResources = resources, MaximumTicks = MaximumTicks,
                    DecisionIntervalTicks = DecisionIntervalTicks,
                    Buildings = [new(definitions.Roles[BuildOrderRoles.Headquarters])], Sources = sources,
                };
                int[] allowed = Enumerable.Range(1, sourceCount).Where(id => i % 4 != 3 || id == sourceCount).ToArray();
                episodes.Add(new(name, definitions, scenario, demand, new(random.Next(0, 6) * 100, allowed)));
            }
        }
        return episodes.ToArray();
    }
}
