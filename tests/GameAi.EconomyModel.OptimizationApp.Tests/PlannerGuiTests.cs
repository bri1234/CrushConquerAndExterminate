using GameAi.BuildOrder;
using GameAi.BuildPlanner;
using GameAi.EconomyModel.OptimizationApp.Gui;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.OptimizationApp.Tests;

/// <summary>Checks the background planning of the Planner tab.</summary>
public sealed class PlannerGuiTests
{
    /// <summary>Gets the path of an example file supplied with the application.</summary>
    private static string Example(string file) => Path.Combine(AppContext.BaseDirectory, "Configuration", file);

    /// <summary>Gets the path of a test input file.</summary>
    private static string TestData(string file) => Path.Combine(AppContext.BaseDirectory, "TestData", file);

    /// <summary>
    /// A plan is simulated in the selected scenario, and a second plan for the same inputs reuses the
    /// planner, so it needs far fewer new simulations than the first, which computes the references.
    /// </summary>
    [Fact]
    public void SessionPlansAndReusesThePlanner()
    {
        using var session = new PlannerSession();
        string[] scenarios = [Example("economy-scenario-variant1.json")];
        session.Start(GameSpriteFaction.Mechanoids, scenarios, StrategyPriorities.EconomyOnly);
        Wait(session);
        Assert.Equal("Completed", session.Status);
        var first = session.Outcome!;
        var run = Assert.Single(first.Runs);
        Assert.Equal(first.Plan.Axes.Economy, run.Model.TotalIncome);
        Assert.Contains(run.Strategy.Steps, s => s.Value == run.Definitions.Roles[BuildOrderRoles.HighYieldBuilding]);

        session.Start(GameSpriteFaction.Mechanoids, scenarios, new StrategyPriorities(1, 0, 1));
        Wait(session);
        Assert.Equal("Completed", session.Status);
        var second = session.Outcome!.Plan;
        Assert.True(second.Axes.Defense > 0);
        Assert.Equal(first.Plan.References, second.References);
        Assert.True(second.Evaluations - first.Plan.Evaluations < first.Plan.Evaluations);
    }

    /// <summary>A scenario of another faction is reported as an error instead of a plan.</summary>
    [Fact]
    public void SessionReportsScenarioOfOtherFaction()
    {
        using var session = new PlannerSession();
        session.Start(GameSpriteFaction.Mechanoids, [TestData("economy-far-oil.json")], StrategyPriorities.EconomyOnly);
        Wait(session);
        Assert.Equal("Error", session.Status);
        Assert.Contains("initial building 72", session.Error);
    }

    /// <summary>The plan description names the backbone variant and both packages.</summary>
    [Fact]
    public void DescribesThePlanParameters()
    {
        string text = PlannerTab.Describe(new PlanCandidate(LowYieldFirst: true, TowerCount: 2, AttackValueLevel: 4));
        Assert.Contains("low-yield first", text);
        Assert.Contains("2 × TowerLevel1", text);
        Assert.Contains("InfantryType1 worth 2000", text);
    }

    /// <summary>Polls a planner session until it completes or two minutes have passed.</summary>
    private static void Wait(PlannerSession session)
    {
        var timeout = DateTime.UtcNow.AddMinutes(2);
        while (session.IsBusy && DateTime.UtcNow < timeout)
        {
            Thread.Sleep(50);
            session.Poll();
        }
    }
}
