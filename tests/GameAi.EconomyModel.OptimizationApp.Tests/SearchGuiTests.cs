using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.OptimizationApp.Gui;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.OptimizationApp.Tests;

/// <summary>Checks the form values and the background search of the graphical optimization.</summary>
public sealed class SearchGuiTests
{
    /// <summary>Gets the path of an example file supplied with the application.</summary>
    private static string Example(string file) => Path.Combine(AppContext.BaseDirectory, "Configuration", file);

    /// <summary>Gets the path of a test input file.</summary>
    private static string TestData(string file) => Path.Combine(AppContext.BaseDirectory, "TestData", file);

    /// <summary>Search defaults are usable, and loading another objective preserves all edited search parameters.</summary>
    [Fact]
    public void ObjectiveLoadingPreservesSearchSettings()
    {
        var settings = new SearchGuiSettings();
        Assert.True(File.Exists(settings.ObjectiveFile));
        Assert.True(File.Exists(settings.ScenarioFile));
        Assert.Equal(GameSpriteFaction.Mechanoids, settings.Faction);
        Assert.Throws<InvalidOperationException>(settings.Create);
        settings.Load(settings.ObjectiveFile);
        Assert.NotEmpty(settings.Create().Search!.Tokens);
        settings.Tokens = ["Upgrade:VehicleFactory", "Tanker", "PowerStation", "Unknown"];
        settings.UseStagnation = false;
        settings.Generations = 7;
        Assert.Equal(15, settings.Create().Search!.RestartAfter);
        settings.UseRestart = false;
        settings.TournamentSize = 3;
        settings.CrossoverRate = 0.5;
        var search = settings.Create().Search!;
        Assert.Null(search.RestartAfter);
        Assert.Equal((3, 0.5), (search.TournamentSize, search.CrossoverRate));
        Assert.Equal(["PowerStation", "Upgrade:VehicleFactory", "Tanker"], search.Tokens);
        Assert.Null(search.Stagnation);
        Assert.Equal(7, search.Generations);
        Assert.Equal(settings.Objective, settings.Create().Objective);
        Assert.Empty(settings.Create().Scenarios);
        Assert.Equal([settings.ScenarioFile], settings.ScenarioFiles());
        settings.SecondScenarioFile = TestData("economy-far-oil.json");
        settings.Load(TestData("economy-objective-oil.json"));
        Assert.Equal([settings.ScenarioFile, settings.SecondScenarioFile], settings.ScenarioFiles());
        var reloaded = settings.Create();
        Assert.Equal(settings.Objective, reloaded.Objective);
        Assert.Equal("InfantryType1", Assert.Single(reloaded.Objective.Requirements).Select);
        Assert.Equal(search.Tokens, reloaded.Search!.Tokens);
        Assert.Equal(search.Generations, reloaded.Search.Generations);
        Assert.Null(reloaded.Search.Stagnation);
    }

    /// <summary>Every offered token of every faction resolves to a distinct build step.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void TokenCatalogOffersResolvableSteps(GameSpriteFaction faction)
    {
        var tokens = SearchTokenCatalog.For(faction);
        var catalog = BuildOrderEconomyPolicy.Catalog(GameEconomyDefinitions.Capture(faction), 4);
        Assert.Contains("Upgrade:VehicleFactory", tokens);
        Assert.Equal(tokens.Count, tokens.Distinct().Count());
        Assert.All(tokens, token => Assert.True(BuildOrderFormat.ParseToken(token, catalog).IsStep));
    }

    /// <summary>A short search from an empty build order completes and runs the best build order in every scenario.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SessionSearchesAndRunsScenarios(bool useSecondScenario)
    {
        var settings = new SearchGuiSettings
        {
            Faction = GameSpriteFaction.Remnants,
            ScenarioFile = TestData("economy-near-oil.json"),
            SecondScenarioFile = useSecondScenario ? TestData("economy-far-oil.json") : "",
            Generations = 3,
            Children = 4,
        };
        settings.Load(settings.ObjectiveFile);
        using var session = new SearchSession();
        session.Start(settings.Create(), settings.Faction, settings.ScenarioFiles(), []);
        Assert.True(session.IsBusy);
        Wait(session);
        Assert.Equal("Completed", session.Status);
        var outcome = session.Outcome!;
        Assert.Equal(4, session.History.Count);
        Assert.Equal(useSecondScenario ? ["near-oil", "far-oil"] : new[] { "near-oil" }, outcome.Runs.Select(r => r.Name));
        Assert.All(outcome.Runs.Zip(outcome.Configuration.Scenarios), run => Assert.Equal(run.Second.MaximumTicks, run.First.Model.FinalTick));
        Assert.All(outcome.Runs, run => Assert.Equal(outcome.StepTokens.Count, run.Steps.Count));
        Assert.NotEmpty(outcome.StepTokens);
        Assert.Contains("build-order-2", outcome.StrategyJson);
    }

    /// <summary>The default search captures the Mechanoids definitions that its example scenario requires.</summary>
    [Fact]
    public void SessionSearchesSelectedFaction()
    {
        var settings = new SearchGuiSettings { Generations = 1, Children = 2 };
        settings.Load(settings.ObjectiveFile);
        using var session = new SearchSession();
        session.Start(settings.Create(), settings.Faction, settings.ScenarioFiles(), []);
        Wait(session);
        Assert.Equal("Completed", session.Status);
        Assert.Equal(GameSpriteFaction.Mechanoids, session.Outcome!.Faction);
        Assert.Equal(["mechanoids-camp-variant1"], session.Outcome.Runs.Select(r => r.Name));
    }

    /// <summary>Stopping after the first rated generation leaves a build order that can be saved.</summary>
    [Fact]
    public void StoppedSearchKeepsBestBuildOrder()
    {
        var settings = new SearchGuiSettings
        {
            Generations = 100000,
            Children = 2,
            UseStagnation = false,
            UseRestart = false,
        };
        settings.Load(settings.ObjectiveFile);
        using var session = new SearchSession();
        session.Start(settings.Create(), settings.Faction, settings.ScenarioFiles(), []);

        var timeout = DateTime.UtcNow.AddSeconds(30);
        while (session.History.Count == 0 && session.IsBusy && DateTime.UtcNow < timeout)
        {
            Thread.Sleep(20);
            session.Poll();
        }
        Assert.NotEmpty(session.History);
        session.Stop();
        Wait(session);

        Assert.Equal("Stopped", session.Status);
        var outcome = Assert.IsType<SearchOutcome>(session.Outcome);
        Assert.True(outcome.IsPartial);
        Assert.Empty(outcome.Runs);
        Assert.NotEmpty(outcome.Result.History);
        Assert.Contains("build-order-2", outcome.StrategyJson);
        Assert.Equal(outcome.Result.Strategy.Steps.Count, outcome.StepTokens.Count);
    }

    /// <summary>A scenario of another faction is rejected with the definition identifier that does not fit.</summary>
    [Fact]
    public void SessionRejectsScenarioOfOtherFaction()
    {
        var settings = new SearchGuiSettings
        {
            Faction = GameSpriteFaction.Remnants,
            ScenarioFile = Example("economy-scenario-variant1.json"),
        };
        settings.Load(settings.ObjectiveFile);
        using var session = new SearchSession();
        session.Start(settings.Create(), settings.Faction, settings.ScenarioFiles(), []);
        Wait(session);
        Assert.Equal("Error", session.Status);
        Assert.Contains("initial building 74", session.Error);
    }

    /// <summary>Polls a search session until it completes or two minutes have passed.</summary>
    private static void Wait(SearchSession session)
    {
        var timeout = DateTime.UtcNow.AddMinutes(2);
        while (session.IsBusy && DateTime.UtcNow < timeout)
        {
            Thread.Sleep(50);
            session.Poll();
        }
    }

    /// <summary>The simulation workflow preserves income and build times and evaluates only when an objective is selected.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SessionSimulatesMechanoidsBuildOrder(bool evaluate)
    {
        using var session = new SimulationSession();
        session.Start(Example("economy-scenario-variant1.json"), Example("economy-build-order-variant1.json"), GameSpriteFaction.Mechanoids,
            evaluate ? TestData("economy-objective-variant1.json") : null);

        var timeout = DateTime.UtcNow.AddMinutes(2);
        while (session.IsBusy && DateTime.UtcNow < timeout)
        {
            Thread.Sleep(50);
            session.Poll();
        }

        Assert.Equal("Completed", session.Status);
        var outcome = session.Outcome!;
        Assert.Equal(5000, outcome.Scenario.InitialResources);
        if (evaluate)
        {
            Assert.NotNull(outcome.Objective);
            Assert.True(outcome.Score!.Value.RequirementsMet);
        }
        else
        {
            Assert.Null(outcome.Objective);
            Assert.Null(outcome.Score);
        }
        Assert.Equal(outcome.Model.TotalIncome, outcome.Model.History[^1].TotalIncome);
        Assert.Equal(outcome.Steps.Count, outcome.StepTokens.Count);
        Assert.Equal(outcome.Scenario.MaximumTicks, outcome.Model.FinalTick);
        Assert.Contains(outcome.Steps, step => step.CompletionTick is not null);
        Assert.All(outcome.Steps.Where(step => step.CompletionTick is not null), step =>
            Assert.InRange(step.CompletionTick!.Value, step.StartTick!.Value, outcome.Model.FinalTick));
        Assert.Contains(outcome.StepTokens, token => token == "Produce VehicleType2 (count 8)");
        Assert.Contains(outcome.Model.Completions, completion => completion.ProductId == 66);
    }
}
