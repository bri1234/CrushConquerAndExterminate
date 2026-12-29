using GameAi.BuildOrder;
using Xunit;

namespace GameAi.BuildPlanner.Tests;

/// <summary>Shares one planner, and with it the reference searches and simulated candidates, among the planner tests.</summary>
public sealed class PlannerFixture
{
    /// <summary>The planner for the Mechanoids test scenario.</summary>
    public BuildOrderPlanner Planner { get; } = new(PlannerScenario.Definitions, [PlannerScenario.Create()]);
}

/// <summary>Checks the plans for different priorities in the Mechanoids test scenario.</summary>
public sealed class BuildOrderPlannerTests(PlannerFixture fixture) : IClassFixture<PlannerFixture>
{
    private readonly BuildOrderPlanner _planner = fixture.Planner;

    /// <summary>Pure economy builds neither towers nor combat units and earns at least as much as the plain backbone.</summary>
    [Fact]
    public void EconomyPlanBuildsNoMilitaryAndBeatsTheFallback()
    {
        var plan = _planner.Plan(StrategyPriorities.EconomyOnly);
        Assert.DoesNotContain(plan.Strategy.Steps, s => IsTower(s.Value) || s.Value == PlannerScenario.Infantry);
        var fallback = new PlanAssessment(PlannerScenario.Definitions, [PlannerScenario.Create()], 14400).Assess(_planner.Fallback());
        Assert.True(plan.Axes.Economy >= fallback.Economy, $"{plan.Axes.Economy} < {fallback.Economy}");
        Assert.Equal(1, plan.Normalized.Economy, 3);
    }

    /// <summary>Pure defense starts its towers before the passive-income buildings and reaches the defense reference.</summary>
    [Fact]
    public void DefensePlanBuildsTowersBeforePassiveIncome()
    {
        var plan = _planner.Plan(new StrategyPriorities(1, 0, 0));
        var steps = plan.Strategy.Steps.ToList();
        int tower = steps.FindIndex(s => IsTower(s.Value));
        int passive = steps.FindIndex(s => s.Value == PlannerScenario.Definitions.Roles[BuildOrderRoles.HighYieldBuilding]);
        Assert.True(tower >= 0 && tower < passive);
        Assert.True(plan.Normalized.Defense >= 0.999);
    }

    /// <summary>Equal priorities reach a fair share of every axis.</summary>
    [Fact]
    public void BalancedPlanReachesEveryAxis()
    {
        var normalized = _planner.Plan(new StrategyPriorities(1, 1, 1)).Normalized;
        Assert.All([normalized.Economy, normalized.Defense, normalized.Attack], value => Assert.True(value > 0.2, $"{normalized}"));
    }

    /// <summary>Raising the defense priority against the economy gives more defense and less income.</summary>
    [Fact]
    public void HigherDefensePriorityTradesIncomeForDefense()
    {
        var plans = new[] { 0, 0.5, 1 }.Select(defense => _planner.Plan(new StrategyPriorities(defense, 0, 1)).Axes).ToArray();
        for (int i = 1; i < plans.Length; i++)
        {
            Assert.True(plans[i].Defense > plans[i - 1].Defense, $"{plans[i - 1]} -> {plans[i]}");
            Assert.True(plans[i].Economy < plans[i - 1].Economy, $"{plans[i - 1]} -> {plans[i]}");
        }
    }

    /// <summary>A plan computed in small portions equals the plan computed in one call, and a second planner computes the same plan.</summary>
    [Fact]
    public void PortionsAndSeparatePlannersGiveTheSamePlan()
    {
        var priorities = new StrategyPriorities(0.5, 1, 0.5);
        var expected = _planner.Plan(priorities);
        var job = new BuildOrderPlanner(PlannerScenario.Definitions, [PlannerScenario.Create()]).Start(priorities);
        int portions = 0;
        while (!job.Advance(7))
        {
            portions++;
        }

        Assert.True(portions > 1);
        Assert.Equal(expected.Candidate, job.Result!.Candidate);
        Assert.Equal(expected.Strategy.Steps, job.Result.Strategy.Steps);
        Assert.Equal(expected.Axes, job.Result.Axes);
    }

    /// <summary>Whether a definition is one of the Mechanoids towers.</summary>
    private static bool IsTower(int id) => new[] { BuildOrderRoles.TowerLevel1, BuildOrderRoles.TowerLevel2, BuildOrderRoles.TowerLevel3,
        BuildOrderRoles.TowerLevel4 }.Any(role => PlannerScenario.Definitions.Roles[role] == id);
}
