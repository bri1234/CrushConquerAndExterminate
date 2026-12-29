using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.BuildPlanner.Tests;

/// <summary>Checks the fixed strategies, scenario filtering and reproducible selection.</summary>
public sealed class StrategyBuildOrderPlannerTests
{
    /// <summary>Every built-in opening produces a distinct, usable order for each playable faction.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void AllBuiltInOrdersAreAvailable(GameSpriteFaction faction)
    {
        EconomyDefinitions definitions = GameEconomyDefinitions.Capture(faction);
        var scenario = Scenario(definitions);
        var planner = new StrategyBuildOrderPlanner(definitions, scenario);
        var catalog = BuildOrderEconomyPolicy.Catalog(definitions, scenario.MaximumTechnologyLevel);
        var initial = BuildOrderEconomyPolicy.InitialState(scenario);

        Assert.Equal(6, planner.AvailablePresetIds.Count);
        Assert.Empty(planner.Unavailable);
        var orders = new HashSet<string>();
        foreach (string id in planner.AvailablePresetIds)
        {
            var plan = planner.Plan(id);
            Assert.Equal(id, plan.PresetId);
            Assert.NotEmpty(plan.Strategy.Steps);
            Assert.True(BuildOrderValidator.Validate(plan.Strategy, catalog, initial).IsValid);
            Assert.True(orders.Add(BuildOrderFormat.Write(plan.Strategy, catalog)));
        }
    }

    /// <summary>A seed picks the same preset from the same eligible list.</summary>
    [Fact]
    public void RandomSelectionIsReproducible()
    {
        var first = new StrategyBuildOrderPlanner(PlannerScenario.Definitions, PlannerScenario.Create());
        var second = new StrategyBuildOrderPlanner(PlannerScenario.Definitions, PlannerScenario.Create());

        Assert.Equal(first.Plan(seed: 42).PresetId, second.Plan(seed: 42).PresetId);
        Assert.Equal(first.Plan(seed: 42).PresetId, first.Plan(seed: 42).PresetId);
    }

    /// <summary>Presets requiring another oil field or a higher technology limit are excluded.</summary>
    [Fact]
    public void LowTechSingleOilSourceLeavesInfantryOpening()
    {
        EconomyScenario scenario = PlannerScenario.Create() with
        {
            MaximumTechnologyLevel = 2,
            Sources = [new(50000, 35)],
        };
        var planner = new StrategyBuildOrderPlanner(PlannerScenario.Definitions, scenario);

        Assert.Equal([StrategyBuildOrderPresets.InfantryRush], planner.AvailablePresetIds);
        Assert.Contains(StrategyBuildOrderPresets.AirPower, planner.Unavailable.Keys);
        Assert.Throws<InvalidOperationException>(() => planner.Plan(StrategyBuildOrderPresets.AirPower));
    }

    /// <summary>The caller can replace the built-in list with a named build order.</summary>
    [Fact]
    public void CustomPresetListCanBeSelected()
    {
        int station = PlannerScenario.Definitions.Roles[BuildOrderRoles.PowerStation];
        var order = new BuildOrderStrategy([new(BuildStepKind.Building, station, 1)], [], 0, 1);
        var planner = new StrategyBuildOrderPlanner(PlannerScenario.Definitions, PlannerScenario.Create(),
            [new StrategyBuildOrderPreset("custom", order)]);

        Assert.Equal(["custom"], planner.AvailablePresetIds);
        Assert.Equal("custom", planner.Plan().PresetId);
        Assert.Throws<ArgumentException>(() => planner.Plan("unknown"));
    }

    /// <summary>Faction and preset combinations for economic execution checks.</summary>
    public static IEnumerable<object[]> FactionPresets()
    {
        string[] ids =
        [
            StrategyBuildOrderPresets.OilExpansion, StrategyBuildOrderPresets.ResearchEconomy,
            StrategyBuildOrderPresets.FortifiedOpening, StrategyBuildOrderPresets.InfantryRush,
            StrategyBuildOrderPresets.PassiveIncome, StrategyBuildOrderPresets.AirPower,
        ];
        foreach (GameSpriteFaction faction in new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids })
        {
            foreach (string id in ids)
            {
                yield return [faction, id];
            }
        }
    }

    /// <summary>Each opening reaches its final build step with ordinary starting resources and oil.</summary>
    [Theory]
    [MemberData(nameof(FactionPresets))]
    public void BuiltInOpeningCompletesInEconomyModel(GameSpriteFaction faction, string presetId)
    {
        EconomyDefinitions definitions = GameEconomyDefinitions.Capture(faction);
        EconomyScenario scenario = Scenario(definitions) with { MaximumTicks = 48000 };
        var planner = new StrategyBuildOrderPlanner(definitions, scenario);
        var policy = new BuildOrderEconomyPolicy(planner.Plan(presetId).Strategy);

        new EconomySimulation(definitions, scenario, policy).Run();

        Assert.All(policy.Progress, progress => Assert.True(progress.CompletionTick.HasValue,
            $"{faction}/{presetId}: step {progress.Index} ({progress.Step}) did not complete; skip: {progress.SkipReason}"));
    }

    /// <summary>Creates an ordinary opening scenario for a faction.</summary>
    private static EconomyScenario Scenario(EconomyDefinitions definitions) => new()
    {
        InitialResources = 5000,
        MaximumTechnologyLevel = 5,
        Buildings =
        [
            new(definitions.Roles[BuildOrderRoles.Headquarters]),
            new(definitions.Roles[BuildOrderRoles.OilExtractor], Source: 1),
        ],
        Sources = [new(50000, 35), new(50000, 105), new(50000, 205)],
    };
}
