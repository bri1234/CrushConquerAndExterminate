using System.Diagnostics;
using System.Text.Json.Nodes;
using GameAi.EconomyModel.OptimizationApp.Gui;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.OptimizationApp.Tests;

/// <summary>Checks reading test plans and running their searches one after another.</summary>
public sealed class TestPlanTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("economy-test-plan-").FullName;

    /// <summary>Paths are resolved against the plan's directory, and empty optional paths are omitted.</summary>
    [Fact]
    public void ReadResolvesPathsRelativeToPlan()
    {
        WriteInputs();
        string plan = WritePlan(Entry("first", report: ""), Entry("second", secondScenario: ""));

        TestPlan loaded = TestPlanFormat.Read(plan);

        Assert.Equal(2, loaded.Tests.Count);
        TestPlanTest first = loaded.Tests[0];
        Assert.Equal(GameSpriteFaction.Mechanoids, first.Faction);
        Assert.Equal(PathFor("objective.json"), first.ObjectiveFile);
        Assert.Equal([PathFor("near.json"), PathFor("far.json")], first.ScenarioFiles);
        Assert.Equal(PathFor(Path.Combine("results", "first.json")), first.BuildOrderFile);
        Assert.Equal("first", first.Name);
        Assert.Null(first.ReportFile);
        Assert.Equal([PathFor("near.json")], loaded.Tests[1].ScenarioFiles);
        Assert.Equal(PathFor(Path.Combine("results", "second-report.json")), loaded.Tests[1].ReportFile);
    }

    /// <summary>A wrong schema, an empty list, a shared output file or a missing input rejects the whole plan.</summary>
    [Fact]
    public void ReadRejectsInvalidPlans()
    {
        WriteInputs();
        string plan = WritePlan(Entry("first"));
        JsonObject document = JsonNode.Parse(File.ReadAllText(plan))!.AsObject();
        document["Schema"] = "wrong-format";
        File.WriteAllText(plan, document.ToJsonString());
        Assert.Throws<InvalidDataException>(() => TestPlanFormat.Read(plan));

        Assert.Throws<InvalidDataException>(() => TestPlanFormat.Read(WritePlan()));
        Assert.Throws<InvalidDataException>(() => TestPlanFormat.Read(WritePlan(Entry("same"), Entry("same"))));
        Assert.Throws<InvalidDataException>(() => TestPlanFormat.Read(WritePlan(Entry("first", faction: "None"))));

        File.Delete(PathFor("far.json"));
        Assert.Throws<InvalidDataException>(() => TestPlanFormat.Read(WritePlan(Entry("first"))));
    }

    /// <summary>
    /// The runner skips a test whose build order exists, runs the others and saves build order and report;
    /// a failed load keeps the previous plan.
    /// </summary>
    [Fact]
    public void RunnerSkipsExistingResultsAndSavesTheOthers()
    {
        WriteInputs();
        string plan = WritePlan(Entry("existing"), Entry("computed"));
        Directory.CreateDirectory(PathFor("results"));
        File.WriteAllText(PathFor(Path.Combine("results", "existing.json")), "{}");
        var runner = new TestPlanRunner();
        runner.Load(plan);
        Assert.Throws<FileNotFoundException>(() => runner.Load(PathFor("missing-plan.json")));
        Assert.Equal(2, runner.Plan!.Tests.Count);

        using var session = new SearchSession();
        runner.Start(session, new BuildOrderSearchSettings
        {
            Generations = 1,
            Parents = 1,
            Children = 1,
            MaximumSteps = 2,
            Tokens = ["PowerStation"],
        });
        var timer = Stopwatch.StartNew();
        while (runner.IsRunning && timer.Elapsed < TimeSpan.FromMinutes(2))
        {
            Thread.Sleep(20);
            session.Poll();
            runner.Update(session);
        }

        Assert.False(runner.IsRunning);
        Assert.Equal("skipped: build order exists", runner.States[0]);
        Assert.StartsWith("saved:", runner.States[1]);
        Assert.Equal("{}", File.ReadAllText(PathFor(Path.Combine("results", "existing.json"))));
        Assert.Equal("build-order-2", JsonNode.Parse(File.ReadAllText(PathFor(Path.Combine("results", "computed.json"))))!["Schema"]!.GetValue<string>());
        Assert.Equal("Mechanoids", JsonNode.Parse(File.ReadAllText(PathFor(Path.Combine("results", "computed-report.json"))))!["Faction"]!.GetValue<string>());
    }

    /// <summary>Writes an income objective and a near and a far Mechanoids scenario with a short time limit.</summary>
    private void WriteInputs()
    {
        File.WriteAllText(PathFor("objective.json"), EconomyConfigurationFormat.WriteObjective(new()
        {
            Terms = [new(EconomyMeasure.Income, 1)],
        }));
        foreach (var (name, travel) in new[] { ("near", 35), ("far", 105) })
        {
            File.WriteAllText(PathFor(name + ".json"), $$"""
                {
                  "Schema": "economy-scenario-1",
                  "Name": "{{name}}",
                  "InitialResources": 5000,
                  "MaximumTicks": 400,
                  "Buildings": [ { "DefinitionId": 74 }, { "DefinitionId": 89, "Source": 1 } ],
                  "Sources": [ { "Oil": 50000, "TravelTicks": {{travel}} } ]
                }
                """);
        }
    }

    /// <summary>Creates one plan entry whose result files are named after the test.</summary>
    private static JsonObject Entry(string name, string faction = "Mechanoids", string secondScenario = "far.json", string? report = null) => new()
    {
        ["Faction"] = faction,
        ["ObjectiveFile"] = "objective.json",
        ["ScenarioFile"] = "near.json",
        ["SecondScenarioFile"] = secondScenario,
        ["BuildOrderFile"] = $"results/{name}.json",
        ["ReportFile"] = report ?? $"results/{name}-report.json",
    };

    /// <summary>Writes a plan with the given entries and returns its path.</summary>
    private string WritePlan(params JsonObject[] entries)
    {
        string path = PathFor("plan.json");
        var document = new JsonObject { ["Schema"] = TestPlanFormat.Schema, ["Tests"] = new JsonArray(entries) };
        File.WriteAllText(path, document.ToJsonString());
        return path;
    }

    /// <summary>Resolves a file path inside the temporary test directory.</summary>
    private string PathFor(string name) => Path.Combine(_directory, name);

    /// <summary>Removes the temporary test directory after the test.</summary>
    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
