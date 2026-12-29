using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace GameAi.EconomyModel.OptimizationApp.Tests;

/// <summary>Checks configuration schema enforcement and the supplied example documents.</summary>
public sealed class EconomyConfigurationFormatTests
{
    /// <summary>Loads each application example and test input with its corresponding reader.</summary>
    [Theory]
    [InlineData("Configuration", "economy-scenario-variant1.json", EconomyConfigurationFormat.ScenarioSchema)]
    [InlineData("Configuration", "economy-objective.json", EconomyConfigurationFormat.ObjectiveSchema)]
    [InlineData("TestData", "economy-near-oil.json", EconomyConfigurationFormat.ScenarioSchema)]
    [InlineData("TestData", "economy-far-oil.json", EconomyConfigurationFormat.ScenarioSchema)]
    [InlineData("TestData", "economy-objective-variant1.json", EconomyConfigurationFormat.ObjectiveSchema)]
    [InlineData("TestData", "economy-objective-oil.json", EconomyConfigurationFormat.ObjectiveSchema)]
    public void ReadsExample(string directory, string file, string schema)
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, directory, file));
        Assert.NotNull(Read(json, schema));
    }

    /// <summary>Rejects missing, mistyped, and wrong identifiers, including another file format.</summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"Schema\":null}")]
    [InlineData("{\"Schema\":1}")]
    [InlineData("{\"Schema\":{}}")]
    [InlineData("{\"Schema\":\"\"}")]
    [InlineData("{\"Schema\":\"build-order-2\"}")]
    [InlineData("{\"Schema\":\"economy-validation-1\"}")]
    [InlineData("{\"Schema\":\"economy-scenario-2\"}")]
    [InlineData("{\"Schema\":\"ECONOMY-SCENARIO-1\"}")]
    [InlineData("{\"schema\":\"economy-scenario-1\"}")]
    public void RejectsInvalidSchema(string json)
    {
        foreach (string schema in Schemas())
        {
            var error = Assert.Throws<InvalidDataException>(() => Read(json, schema));
            Assert.Equal($"Expected the schema {schema}.", error.Message);
        }
    }

    /// <summary>Accepts only the identifier for the requested format and still rejects unknown fields.</summary>
    [Fact]
    public void DistinguishesFormatsAndRejectsUnknownFields()
    {
        foreach (string schema in Schemas())
        {
            var document = new JsonObject { ["Schema"] = schema };
            Assert.NotNull(Read(document.ToJsonString(), schema));
            foreach (string other in Schemas().Where(other => other != schema))
            {
                Assert.Throws<InvalidDataException>(() => Read(document.ToJsonString(), other));
            }

            document["Unknown"] = true;
            Assert.Throws<JsonException>(() => Read(document.ToJsonString(), schema));
        }
    }

    /// <summary>The scenario writer creates a flat document without a wrapper, goals or script.</summary>
    [Fact]
    public void WritesReadableScenarioSchema()
    {
        string json = EconomyConfigurationFormat.WriteScenario(new()
        {
            Name = "written",
            InitialResources = 1234
        });
        var scenario = EconomyConfigurationFormat.ReadScenario(json);
        Assert.Equal("written", scenario.Name);
        Assert.Equal(1234, scenario.InitialResources);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.TryGetProperty("Name", out _));
        Assert.False(document.RootElement.TryGetProperty("Scenario", out _));
        Assert.False(document.RootElement.TryGetProperty("Targets", out _));
        Assert.False(document.RootElement.TryGetProperty("ObjectiveMode", out _));
        Assert.False(document.RootElement.TryGetProperty("Script", out _));
    }

    /// <summary>Rejects the removed wrapper even when the caller supplies the new schema.</summary>
    [Fact]
    public void RejectsNestedValidationFormat() => Assert.Throws<JsonException>(() =>
        EconomyConfigurationFormat.ReadScenario("""{"Schema":"economy-scenario-1","Scenario":{}}"""));

    /// <summary>Scenario files cannot embed goals, the removed goal-dependent stop mode or a validation script.</summary>
    [Theory]
    [InlineData("Targets", "[]")]
    [InlineData("ObjectiveMode", "\"TimeToTargets\"")]
    [InlineData("Objective", "{}")]
    [InlineData("Script", "[]")]
    public void RejectsForeignFieldsInScenario(string field, string value) => Assert.Throws<JsonException>(() =>
        EconomyConfigurationFormat.ReadScenario($$"""{"Schema":"economy-scenario-1","{{field}}":{{value}}}"""));

    /// <summary>Objective files reject scenarios, shared start overrides, and search parameters.</summary>
    [Theory]
    [InlineData("Scenarios", "[]")]
    [InlineData("Start", "{}")]
    [InlineData("Search", "{}")]
    [InlineData("Search", "null")]
    public void RejectsRuntimeSettingsInObjective(string field, string value) => Assert.Throws<JsonException>(() =>
        EconomyConfigurationFormat.ReadObjective($$"""{"Schema":"economy-objective-1","{{field}}":{{value}}}"""));

    /// <summary>Objectives have no time limit of their own; the scenario's time limit applies.</summary>
    [Fact]
    public void RejectsHorizonInObjective() => Assert.Throws<JsonException>(() =>
        EconomyConfigurationFormat.ReadObjective("""{"Schema":"economy-objective-1","Objective":{"Horizon":100}}"""));

    /// <summary>Saving an objective preserves its requirements and terms without any search or scenario state.</summary>
    [Fact]
    public void RoundTripsObjectiveOnly()
    {
        var objective = new EconomyObjective
        {
            Aggregate = EconomyAggregate.Min,
            Requirements = [new(EconomyMeasure.ProducedUnits, 8, "CombatUnits")],
            Terms = [new(EconomyMeasure.Income, 2)],
        };
        string json = EconomyConfigurationFormat.WriteObjective(objective);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(["Schema", "Objective"], document.RootElement.EnumerateObject().Select(p => p.Name));
        var loaded = EconomyConfigurationFormat.ReadObjective(json);
        Assert.Equal(EconomyAggregate.Min, loaded.Aggregate);
        Assert.Equal(objective.Requirements, loaded.Requirements);
        Assert.Equal(objective.Terms, loaded.Terms);
    }

    /// <summary>Scoring and search require one or two explicit scenario files before any file is read.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void RejectsInvalidScenarioCount(int count) => Assert.Throws<ArgumentException>(() =>
        EconomyConfigurationFormat.ReadScenarios(Enumerable.Repeat("unused.json", count).ToArray()));

    /// <summary>Returns the schema identifiers accepted by the configuration readers.</summary>
    private static string[] Schemas() => [EconomyConfigurationFormat.ScenarioSchema, EconomyConfigurationFormat.ObjectiveSchema];

    /// <summary>Dispatches a document to the reader for the expected format.</summary>
    private static object Read(string json, string schema) => schema switch
    {
        EconomyConfigurationFormat.ScenarioSchema => EconomyConfigurationFormat.ReadScenario(json),
        EconomyConfigurationFormat.ObjectiveSchema => EconomyConfigurationFormat.ReadObjective(json),
        _ => throw new ArgumentException("Unknown test schema.", nameof(schema)),
    };
}
