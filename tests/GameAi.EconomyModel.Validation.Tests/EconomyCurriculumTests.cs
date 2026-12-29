using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks strategy visibility, replaceable upgrade goals, data partitions and economic reward priorities.</summary>
public sealed class EconomyCurriculumTests
{
    /// <summary>Future strategy changes are absent from the current demand and phase transitions withdraw old goals.</summary>
    [Fact]
    public void DemandPublishesOnlyTheCurrentPhase()
    {
        var episode = new EconomyHeadlessEpisode("schedule", GameSpriteFaction.Remnants, 1, 5000, 30, MaximumTicks: 2000)
        {
            DemandPhases = [new(0, [new("InfantryType1", 8)]), new(800, [], new(1, 2, 1)),
                new(1200, [new("InfantryType2", 12, Priority: EconomyGoalPriority.Urgent, DeadlineAfterTicks: 500)])],
        };
        episode.Validate();
        var definitions = GameEconomyDefinitions.Capture();
        Assert.Equal(8, Assert.IsType<EconomyUnitGoal>(Assert.Single(episode.PhaseAt(799).CreateDemand(definitions, null).Goals)).Count);
        Assert.Empty(episode.PhaseAt(800).CreateDemand(definitions, null).Goals);
        Assert.True(episode.PhaseAt(800).CreateDemand(definitions, null).Capacity.AllowsInvestment);
        var goal = Assert.IsType<EconomyUnitGoal>(Assert.Single(episode.PhaseAt(1200).CreateDemand(definitions, null).Goals));
        Assert.Equal(definitions.Roles["InfantryType2"], goal.ProductId);
        Assert.Equal(1700, goal.DeadlineTick);
        Assert.Equal(EconomyGoalPriority.Urgent, goal.Priority);
    }

    /// <summary>Technology requests follow a replacement instance after destruction instead of retaining an unavailable ID.</summary>
    [Fact]
    public void UpgradeGoalIsReplacedAfterBuildingLoss()
    {
        var definitions = GameEconomyDefinitions.Capture();
        int product = definitions.Roles["InfantryFactory"];
        var phase = new EconomyHeadlessDemandPhase(0, [new("InfantryFactory", 2, EconomyHeadlessGoalKind.Upgrade)]);
        var state = new EconomyObservation(0, 5000, [new(10, product, 0)], new Dictionary<int, EconomyUnitCount>(), [], []);
        var first = Assert.IsType<EconomyUpgradeGoal>(Assert.Single(phase.CreateDemand(definitions, state).Goals));
        Assert.Equal(10, first.BuildingId);
        Assert.IsType<EconomyBuildingGoal>(Assert.Single(phase.CreateDemand(definitions, state with { Buildings = [] }).Goals));
        var replacement = Assert.IsType<EconomyUpgradeGoal>(Assert.Single(phase.CreateDemand(definitions,
            state with { Buildings = [new(20, product, 0)] }).Goals));
        Assert.Equal(20, replacement.BuildingId);
        Assert.NotEqual(first.Id, replacement.Id);
    }

    /// <summary>Capacity and technology for one role coexist without duplicate building prerequisites or positional goal IDs.</summary>
    [Fact]
    public void BuildingCapacityAndTechnologyCanBeRequestedTogether()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var phase = new EconomyHeadlessDemandPhase(0,
            [new("InfantryFactory", 2, EconomyHeadlessGoalKind.Buildings), new("InfantryFactory", 2, EconomyHeadlessGoalKind.Upgrade)]);
        phase.Validate(1000);
        Assert.Single(phase.CreateDemand(definitions, null).Goals);
        var state = new EconomyObservation(100, 5000, [new(10, definitions.Roles["InfantryFactory"], 0)],
            new Dictionary<int, EconomyUnitCount>(), [], []);
        var goals = phase.CreateDemand(definitions, state).Goals;
        Assert.Equal(2, goals.Count);
        var reordered = (phase with { Goals = phase.Goals.Reverse().ToArray() }).CreateDemand(definitions, state).Goals;
        Assert.Equal(goals.Select(goal => goal.Id).Order(), reordered.Select(goal => goal.Id).Order());
    }

    /// <summary>All factions and curriculum categories appear in each independently seeded map partition.</summary>
    [Fact]
    public void GeneratedPartitionsAreDisjointAndReproducible()
    {
        var settings = new HeadlessTrainingConfiguration { TrainingPerFaction = 7, ValidationPerFaction = 7, EvaluationPerFaction = 7 };
        var first = settings.Episodes();
        var second = settings.Episodes();
        var all = first.Training.Concat(first.Validation).Concat(first.Evaluation).ToArray();
        Assert.Equal(all.Length, all.Select(episode => episode.Seed).Distinct().Count());
        Assert.Equal(first.Training.Select(episode => episode.Seed), second.Training.Select(episode => episode.Seed));
        Assert.All(first.Training, episode => Assert.Equal(0, episode.MapFamily));
        Assert.All(first.Validation, episode => Assert.Equal(1, episode.MapFamily));
        Assert.All(first.Evaluation, episode => Assert.Equal(2, episode.MapFamily));
        Assert.Equal(7, first.Training.Select(episode => episode.Category).Distinct().Count());
        Assert.Contains(all, episode => episode.Disruptions.Count > 0);
        foreach (var episode in all)
        {
            var definitions = GameEconomyDefinitions.Capture(episode.Faction);
            Assert.All(episode.DemandPhases, phase => Assert.NotNull(phase.CreateDemand(definitions, null)));
        }
    }

    /// <summary>Hand-authored cases cannot accidentally reuse a training seed in final evaluation.</summary>
    [Fact]
    public void ExplicitPartitionOverlapIsRejected()
    {
        var episode = new EconomyHeadlessEpisode("train", GameSpriteFaction.Remnants, 1, 5000, 30);
        var configuration = new HeadlessTrainingConfiguration
        {
            TrainingEpisodes = [episode], ValidationEpisodes = [episode with { Name = "val", Seed = 2 }],
            TestEpisodes = [episode with { Name = "test" }],
        };
        Assert.Throws<ArgumentException>(() => configuration.Episodes());
    }

    /// <summary>Useful income remains valuable above opening money, while production timing dominates a small income gain.</summary>
    [Fact]
    public void ObjectiveRewardsUsefulIncomeAndTimelyOutput()
    {
        double lowIncome = EconomyHeadlessObjective.Score(0.8, 0.7, 0.2, 0.7, 0, 0, 0);
        double usefulIncome = EconomyHeadlessObjective.Score(0.8, 0.7, 0.8, 0.7, 0, 0, 0);
        double delayed = EconomyHeadlessObjective.Score(0.6, 0.3, 1, 0.3, 0, 0, 0);
        Assert.True(usefulIncome > lowIncome);
        Assert.True(lowIncome > delayed);
        Assert.True(EconomyHeadlessObjective.Score(0.8, 0.7, 0.8, 0.7, 1, 1, 1) < usefulIncome);
    }
}
