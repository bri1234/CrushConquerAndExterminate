using GameAi.EconomyModel;
using Xunit;

namespace GameAi.EconomyModel.Tests;

/// <summary>Verifies model invariants independently of any game assembly.</summary>
public sealed class SimulationTests
{
    /// <summary>A deployed extractor vehicle starts automatic deliveries; a deployment without a source is rejected.</summary>
    [Fact]
    public void DeployedExtractorStartsDeliveries()
    {
        var scenario = new EconomyScenario
        {
            Buildings = [new(1), new(4)],
            Units = new() { [3] = 1, [6] = 1 },
            Sources = [new(20, 5)],
            InitialResources = 0,
            MaximumTechnologyLevel = 0,
            MaximumTicks = 200,
        };
        var result = new EconomySimulation(Definitions(), scenario, new ScriptedEconomyPolicy([
            new(0, new(EconomyActionKind.Deploy, 6)),
            new(0, new(EconomyActionKind.Deploy, 6, SourceId: 1)),
        ])).Run();
        Assert.Equal(EconomyActionKind.Deploy, Assert.Single(result.Commands).Action.Kind);
        Assert.Equal(200, result.FinalTick);
        Assert.Equal(1, result.Units[6].Deployed);
        var source = Assert.Single(result.Sources);
        Assert.Equal(0, source.Oil);
        Assert.Equal(result.Buildings.Single(b => b.DefinitionId == 5).Id, source.ExtractorId);
        Assert.Equal((20, 0, 20), (result.TankerIncome, result.PassiveIncome, result.TotalIncome));
        Assert.Equal(20, result.History[^1].TotalIncome);
        Assert.All(result.History, sample => Assert.Equal(0, sample.PassiveIncome));
    }

    /// <summary>A scenario without goals runs to its time limit and can be rated independently afterward.</summary>
    [Fact]
    public void SimulationRunsToTimeLimitWithoutGoals()
    {
        var scenario = new EconomyScenario
        {
            Buildings = [new(1)],
            InitialResources = 100,
            MaximumTechnologyLevel = 0,
            MaximumTicks = 50
        };
        var result = new EconomySimulation(Definitions(), scenario, new ScriptedEconomyPolicy([
            new(0, new(EconomyActionKind.Produce, 2, 1, 2)),
        ])).Run();
        Assert.Equal(50, result.FinalTick);
        Assert.Equal(2, result.Units[2].Available);
        var objective = new EconomyObjective
        {
            Requirements = [new(EconomyMeasure.ProducedUnits, 1, "2", Deadline: 10)],
            Terms = [new(EconomyMeasure.ProducedUnits, 1, "2", Time: EconomyTiming.TimeReached, Target: 1)],
        };
        var score = objective.Score([(scenario, result)], Definitions());
        Assert.True(score.RequirementsMet);
        Assert.Equal(10, score.Value);
    }

    /// <summary>Counts provenance separately and reports the first exact completion boundary.</summary>
    [Fact]
    public void ProducedCountDoesNotCountInitialUnits()
    {
        var scenario = new EconomyScenario
        {
            Buildings = [new(1)],
            Units = new() { [2] = 7 },
            InitialResources = 100,
            DecisionIntervalTicks = 100,
            MaximumTechnologyLevel = 0,
            MaximumTicks = 100,
        };
        var result = new EconomySimulation(Definitions(), scenario, new ScriptedEconomyPolicy([
            new(0, new(EconomyActionKind.Produce, 2, 1, 2)),
        ])).Run();
        Assert.Equal(100, result.FinalTick);
        Assert.Equal([10, 20], result.Completions.Select(c => c.Tick));
        Assert.Equal(9, result.Units[2].Available);
        Assert.Equal(2, result.Units[2].Produced);
        Assert.Equal(80, result.Resources);
        Assert.True(result.SkippedTicks > 10);
        Assert.All(result.History, sample => Assert.True(sample.Resources >= 0));
    }

    /// <summary>An unfunded order remains pending until the time limit without inventing resources.</summary>
    [Fact]
    public void UnfundedOrderRemainsPending()
    {
        var scenario = new EconomyScenario
        {
            Buildings = [new(1)],
            InitialResources = 0,
            MaximumTechnologyLevel = 0,
            MaximumTicks = 100
        };
        var result = new EconomySimulation(Definitions(), scenario, new ScriptedEconomyPolicy([new(0, new(EconomyActionKind.Produce, 2, 1))])).Run();
        Assert.Equal(100, result.FinalTick);
        Assert.Equal(0, result.Resources);
        Assert.Empty(result.Completions);
        Assert.Equal(1, Assert.Single(result.Orders).RemainingCount);
        Assert.Equal(100, result.StalledOrderTicks);
    }

    /// <summary>Checks input constraints instead of letting invalid intervals or sources produce zero-time loops.</summary>
    [Fact]
    public void RejectsInvalidSourceAndDecisionInterval()
    {
        EconomyScenario valid = new()
        {
            Buildings = [new(1)],
            MaximumTechnologyLevel = 0
        };
        Assert.Throws<ArgumentException>(() => new EconomySimulation(Definitions(), valid with { DecisionIntervalTicks = 0 }, new ScriptedEconomyPolicy([])));
        Assert.Throws<ArgumentException>(() => new EconomySimulation(Definitions(), valid with { Sources = [new(TravelTicks: 0)] }, new ScriptedEconomyPolicy([])));
        Assert.Throws<ArgumentException>(() => new EconomySimulation(Definitions(), valid with { Buildings = [new(5)] }, new ScriptedEconomyPolicy([])));
        Assert.Throws<ArgumentException>(() => new EconomySimulation(Definitions(), valid with { Buildings = [new(5, Source: 2)] }, new ScriptedEconomyPolicy([])));
    }

    /// <summary>Uses descriptor amounts and intervals without any hard-coded game building identifiers or rates.</summary>
    [Theory]
    [InlineData(13, 3)]
    [InlineData(2, 9)]
    public void PassiveIncomeUsesSuppliedParameters(int amount, int interval)
    {
        var original = Definitions();
        var definitions = new EconomyDefinitions(original.Products.Values.Select(p => p.Id == 1
                ? p with
                {
                    PassiveIncome = new(amount, interval)
                } : p), original.Upgrades,
            1, 1, 10, 2, 99, "custom-income", original.Rules);
        var scenario = new EconomyScenario
        {
            Buildings = [new(1), new(1)],
            InitialResources = 0,
            MaximumTechnologyLevel = 0,
            MaximumTicks = 1 + 2 * interval,
            DecisionIntervalTicks = 100,
        };
        var result = new EconomySimulation(definitions, scenario, new ScriptedEconomyPolicy([])).Run();
        Assert.Equal(1 + 2 * interval, result.FinalTick);
        Assert.Equal(6 * amount, result.Resources);
        Assert.Equal((0, 6 * amount, 6 * amount), (result.TankerIncome, result.PassiveIncome, result.TotalIncome));
        Assert.Equal(result.TotalIncome, result.History[^1].TotalIncome);
        Assert.Equal(3, result.EventCount);
    }

    /// <summary>Creates a small exact catalog with no game dependency and a ten-oil tanker.</summary>
    private static EconomyDefinitions Definitions() => new([
        new(1, "Factory", 10, 10, 1, 0, true), new(2, "Unit", 10, 10, 1, 0, false),
        new(3, "Tanker", 10, 10, 1, 0, false, IsTanker: true), new(4, "Station", 10, 10, 1, 0, true, GrantedUnitId: 3),
        new(5, "Extractor", 10, 10, 1, 0, true, IsExtractor: true), new(6, "Extractor vehicle", 10, 10, 1, 0, false, DeploymentTarget: 5, DeploymentTicks: 2),
    ], [new(10, 10, 65536)], 1, 1, 10, 10, 99, "test", new TestRules());
}
