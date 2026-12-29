using GameAi.EconomyModel.OptimizationApp.Gui;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.OptimizationApp.Tests;

/// <summary>Exercises GUI search and simulation sessions with independently supplied objectives and scenarios.</summary>
public sealed class SearchInputTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("economy-search-inputs-").FullName;

    /// <summary>Writes small inputs whose resource scores identify the selected scenarios.</summary>
    public SearchInputTests()
    {
        File.WriteAllText(PathFor("objective"), EconomyConfigurationFormat.WriteObjective(new()
        {
            Terms = [new(EconomyMeasure.Resources, 1)],
            Aggregate = EconomyAggregate.Min,
        }));
        File.WriteAllText(PathFor("first"), EconomyConfigurationFormat.WriteScenario(new()
        {
            Name = "first",
            InitialResources = 200,
            MaximumTicks = 10
        }));
        File.WriteAllText(PathFor("second"), EconomyConfigurationFormat.WriteScenario(new()
        {
            Name = "second",
            InitialResources = 100,
            MaximumTicks = 10
        }));
        File.WriteAllText(PathFor("strategy"), """{"Schema":"build-order-2","Steps":[]}""");
    }

    /// <summary>The session combines the objective with UI settings and one or two scenario files.</summary>
    [Theory]
    [InlineData(false, 200)]
    [InlineData(true, 100)]
    public void UsesSelectedScenarios(bool second, int expected)
    {
        var settings = Settings();
        settings.ScenarioFile = PathFor("first");
        if (second)
        {
            settings.SecondScenarioFile = PathFor("second");
        }

        using var session = new SearchSession();
        session.Start(settings.Create(), settings.Faction, settings.ScenarioFiles(), [PathFor("strategy")]);
        Wait(() => session.IsBusy, session.Poll);
        Assert.Equal("Completed", session.Status);
        Assert.Equal(expected, session.Outcome!.Result.Score.Value);
        Assert.Equal(second ? 2 : 1, session.Outcome.Runs.Count);
        Assert.Equal(2, session.History.Count);
    }

    /// <summary>A search never falls back to implicit scenarios or accepts more than two selections.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void RequiresOneOrTwoScenarios(int count)
    {
        using var session = new SearchSession();
        session.Start(Settings().Create(), GameSpriteFaction.Remnants, Enumerable.Repeat(PathFor("first"), count).ToArray(), []);
        Wait(() => session.IsBusy, session.Poll);
        Assert.Equal("Error", session.Status);
        Assert.Contains("one or two scenario files", session.Error);
        Assert.Null(session.Outcome);
    }

    /// <summary>The session rejects an objective file selected as a scenario.</summary>
    [Fact]
    public void RejectsObjectiveFileAsScenario()
    {
        using var session = new SearchSession();
        session.Start(Settings().Create(), GameSpriteFaction.Remnants, [PathFor("objective")], []);
        Wait(() => session.IsBusy, session.Poll);
        Assert.Equal("Error", session.Status);
        Assert.Contains("Expected the schema economy-scenario-1", session.Error);
    }

    /// <summary>A simulation always runs until the scenario limit and is rated there only when an objective is selected.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SimulationHasOptionalEvaluation(bool evaluate)
    {
        File.WriteAllText(PathFor("objective"), EconomyConfigurationFormat.WriteObjective(new()
        {
            Requirements = [new(EconomyMeasure.AvailableUnits, 1, "InfantryType1")],
            Terms = [new(EconomyMeasure.Resources, 1)],
        }));
        using var session = new SimulationSession();
        session.Start(PathFor("first"), PathFor("strategy"), GameSpriteFaction.Remnants, evaluate ? PathFor("objective") : null);
        Wait(() => session.IsBusy, session.Poll);
        Assert.Equal("Completed", session.Status);
        var outcome = session.Outcome!;
        Assert.Equal(10, outcome.Model.FinalTick);
        if (evaluate)
        {
            Assert.Equal(0, outcome.Score!.Value.Fulfillment);
            Assert.Equal(200, outcome.Score.Value.Value);
            Assert.NotNull(outcome.Objective);
        }
        else
        {
            Assert.Null(outcome.Score);
            Assert.Null(outcome.Objective);
        }
    }

    /// <summary>Builds a small search from UI parameters and the separate objective file.</summary>
    private SearchGuiSettings Settings()
    {
        var settings = new SearchGuiSettings
        {
            Faction = GameSpriteFaction.Remnants,
            Generations = 1,
            Children = 2,
            MaximumSteps = 1,
            Tokens = ["InfantryType1"],
        };
        settings.Load(PathFor("objective"));
        return settings;
    }

    /// <summary>Polls a background session with a bounded wait and reports a stuck operation.</summary>
    private static void Wait(Func<bool> busy, Action poll)
    {
        var timeout = DateTime.UtcNow.AddMinutes(1);
        while (busy() && DateTime.UtcNow < timeout)
        {
            Thread.Sleep(20);
            poll();
        }
        Assert.False(busy());
    }

    /// <summary>Resolves a JSON file inside this test's temporary directory.</summary>
    private string PathFor(string name) => Path.Combine(_directory, name + ".json");

    /// <summary>Removes only the temporary directory created for this test.</summary>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
