using System.Text.Json.Nodes;
using GameAi.EconomyModel.OptimizationApp.Gui;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.OptimizationApp.Tests;

/// <summary>Checks saving and restoring the complete Optimization tab configuration.</summary>
public sealed class OptimizationSettingsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("economy-optimization-settings-").FullName;

    /// <summary>Restores all inputs, hidden threshold values, and the referenced objective.</summary>
    [Fact]
    public void RoundTripRestoresOptimizationInputs()
    {
        string objective = PathFor("objective");
        string settingsFile = PathFor("settings");
        File.WriteAllText(objective, EconomyConfigurationFormat.WriteObjective(new()
        {
            Terms = [new(EconomyMeasure.Resources, 1)],
        }));
        var original = new SearchGuiSettings
        {
            Faction = GameSpriteFaction.Remnants,
            ScenarioFile = PathFor("first"),
            SecondScenarioFile = PathFor("second"),
            StrategyFiles = [PathFor("opening"), PathFor("rush")],
            Seed = 42,
            Generations = 9,
            Parents = 3,
            Children = 5,
            TournamentSize = 2,
            CrossoverRate = 0.75,
            MaximumSteps = 12,
            CreditStep = 250,
            UseStagnation = false,
            Stagnation = 4,
            UseRestart = true,
            RestartAfter = 6,
            Tokens = ["Tanker", "Upgrade:VehicleFactory"],
        };
        original.Load(objective);

        original.SaveSettings(settingsFile);
        JsonObject document = JsonNode.Parse(File.ReadAllText(settingsFile))!.AsObject();
        Assert.Equal("economy-optimization-settings-1", document["Schema"]!.GetValue<string>());
        Assert.Equal("objective.json", document["ObjectiveFile"]!.GetValue<string>());
        Assert.Equal("first.json", document["ScenarioFile"]!.GetValue<string>());

        var restored = new SearchGuiSettings();
        restored.LoadSettings(settingsFile);
        Assert.Equal(original.ObjectiveFile, restored.ObjectiveFile);
        Assert.Equal(EconomyMeasure.Resources, Assert.Single(restored.Objective!.Terms).Measure);
        Assert.Equal(original.Faction, restored.Faction);
        Assert.Equal(original.ScenarioFile, restored.ScenarioFile);
        Assert.Equal(original.SecondScenarioFile, restored.SecondScenarioFile);
        Assert.Equal(original.StrategyFiles, restored.StrategyFiles);
        Assert.Equal(original.Seed, restored.Seed);
        Assert.Equal(original.Generations, restored.Generations);
        Assert.Equal(original.Parents, restored.Parents);
        Assert.Equal(original.Children, restored.Children);
        Assert.Equal(original.TournamentSize, restored.TournamentSize);
        Assert.Equal(original.CrossoverRate, restored.CrossoverRate);
        Assert.Equal(original.MaximumSteps, restored.MaximumSteps);
        Assert.Equal(original.CreditStep, restored.CreditStep);
        Assert.Equal(original.UseStagnation, restored.UseStagnation);
        Assert.Equal(original.Stagnation, restored.Stagnation);
        Assert.Equal(original.UseRestart, restored.UseRestart);
        Assert.Equal(original.RestartAfter, restored.RestartAfter);
        Assert.True(original.Tokens.SetEquals(restored.Tokens));
    }

    /// <summary>An invalid schema or missing objective never replaces the active form.</summary>
    [Fact]
    public void FailedLoadPreservesCurrentInputs()
    {
        string objective = PathFor("objective");
        string settingsFile = PathFor("settings");
        File.WriteAllText(objective, EconomyConfigurationFormat.WriteObjective(new()
        {
            Terms = [new(EconomyMeasure.Resources, 1)],
        }));
        var saved = new SearchGuiSettings { Seed = 99, ScenarioFile = PathFor("saved-scenario") };
        saved.Load(objective);
        saved.SaveSettings(settingsFile);

        var current = new SearchGuiSettings { Seed = 7, ScenarioFile = PathFor("current-scenario") };
        current.Load(objective);
        JsonObject document = JsonNode.Parse(File.ReadAllText(settingsFile))!.AsObject();
        document["Schema"] = "wrong-format";
        File.WriteAllText(settingsFile, document.ToJsonString());
        Assert.Throws<InvalidDataException>(() => current.LoadSettings(settingsFile));
        Assert.Equal(7, current.Seed);
        Assert.Equal(PathFor("current-scenario"), current.ScenarioFile);

        saved.SaveSettings(settingsFile);
        File.Delete(objective);
        Assert.Throws<FileNotFoundException>(() => current.LoadSettings(settingsFile));
        Assert.Equal(7, current.Seed);
        Assert.Equal(PathFor("current-scenario"), current.ScenarioFile);
        Assert.NotNull(current.Objective);
    }

    /// <summary>Resolves a test file path inside the temporary settings directory.</summary>
    private string PathFor(string name) => Path.Combine(_directory, name + ".json");

    /// <summary>Removes the temporary settings directory after the test.</summary>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
