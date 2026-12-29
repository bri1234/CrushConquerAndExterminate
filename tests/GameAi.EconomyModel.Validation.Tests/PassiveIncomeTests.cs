using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Economy;
using GameCoreLib.Production;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Compares passive-income events with actual lockstep payments and production.</summary>
public sealed class PassiveIncomeTests
{
    /// <summary>Reads all faction variants from current rules and observes exact payments through the time limit.</summary>
    [Theory]
    [InlineData(90, 21)]
    [InlineData(91, 21)]
    [InlineData(92, 21)]
    [InlineData(93, 7)]
    [InlineData(94, 7)]
    [InlineData(95, 7)]
    public void InitialBuildingPaymentsMatchGame(int id, int amount)
    {
        var definitions = GameEconomyDefinitions.Capture(ProductionDefinitionCatalog.Get(id).Faction);
        var income = Assert.IsType<EconomyIncome>(definitions.Products[id].PassiveIncome);
        Assert.Equal(PassiveResourceIncome.ForBuilding(id)!.Amount, income.Amount);
        Assert.Equal(120, income.IntervalTicks);
        var scenario = new EconomyScenario
        {
            Buildings = [new(id)],
            InitialResources = 0,
            DecisionIntervalTicks = 5000,
            MaximumTicks = 1201,
        };
        var result = new EconomySimulation(definitions, scenario, new ScriptedEconomyPolicy([])).Run();
        Assert.Equal(1201, result.FinalTick);
        Assert.Equal(amount * 11, result.Resources);
        Assert.True(result.EventCount <= 11);
        Assert.True(result.SkippedTicks > 1100);
        AssertReplay(definitions, scenario, result);
    }

    /// <summary>Checks the first payment at construction completion and independently phased later payments.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ConstructedBuildingsMatchGame(int speed)
    {
        var definitions = GameEconomyDefinitions.Capture();
        var scenario = new EconomyScenario
        {
            Buildings = [new(72, 5), new(93)],
            InitialResources = 6000,
            BuildingSpeed = speed,
            MaximumTicks = 3600,
        };
        var result = new EconomySimulation(definitions, scenario, new ScriptedEconomyPolicy([
            new(0, new(EconomyActionKind.Produce, 90, 1)),
            new(100, new(EconomyActionKind.Produce, 93, 1)),
        ])).Run();
        Assert.Equal(2, result.Completions.Count);
        long expected = 6000 - 3000 + 7 * 30;
        foreach (var completion in result.Completions)
        {
            var income = definitions.Products[completion.ProductId].PassiveIncome!;
            expected += income.Amount * (1 + (result.FinalTick - completion.Tick) / income.IntervalTicks);
        }
        Assert.Equal(expected, result.Resources);
        AssertReplay(definitions, scenario, result);
    }

    /// <summary>Allows passive payouts to repeatedly restart unfunded unit production without inventing resources.</summary>
    [Fact]
    public void PassiveIncomeRestartsStarvedProduction()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var scenario = new EconomyScenario
        {
            Buildings = [new(75), new(90), new(93)],
            InitialResources = 0,
            MaximumTicks = 2400,
            DecisionIntervalTicks = 5000,
        };
        var result = new EconomySimulation(definitions, scenario, new ScriptedEconomyPolicy([
            new(0, new(EconomyActionKind.Produce, 6, 1, 2)),
        ])).Run();
        Assert.Equal(2, result.Units[6].Produced);
        Assert.True(result.StalledOrderTicks > 0);
        Assert.True(result.SkippedTicks > 0);
        Assert.Equal(28 * (1 + (result.FinalTick - 1) / 120) - 2 * definitions.Products[6].Cost, result.Resources);
        Assert.Equal(result.Resources + 2 * definitions.Products[6].Cost, result.PassiveIncome);
        Assert.Equal(0, result.TankerIncome);
        AssertReplay(definitions, scenario, result);
    }

    /// <summary>Reports concrete differences if the game and event model disagree.</summary>
    private static void AssertReplay(EconomyDefinitions definitions, EconomyScenario scenario, EconomyResult result)
    {
        var replay = GameEconomyReplay.Validate(definitions, scenario, result);
        Assert.True(replay.Matches, System.Text.Json.JsonSerializer.Serialize(replay));
    }
}
