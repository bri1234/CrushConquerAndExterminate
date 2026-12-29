using System.Text.Json;
using System.Text.Json.Nodes;

namespace GameAi.EconomyModel.OptimizationApp;

/// <summary>Reads configuration documents with a required schema identifier at the root.</summary>
internal static class EconomyConfigurationFormat
{
    /// <summary>Shared JSON options for configuration files and GUI exports; unknown fields are rejected.</summary>
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Identifies a simulation scenario.</summary>
    public const string ScenarioSchema = "economy-scenario-1";

    /// <summary>Identifies an objective document.</summary>
    public const string ObjectiveSchema = "economy-objective-1";

    /// <summary>Reads a standalone scenario after checking its schema.</summary>
    public static EconomyScenario ReadScenario(string json) => Read<EconomyScenario>(json, ScenarioSchema);

    /// <summary>Reads an objective independently of runtime scenarios and search parameters.</summary>
    public static EconomyObjective ReadObjective(string json) => Read<ObjectiveFile>(json, ObjectiveSchema).Objective;

    /// <summary>Loads an optional objective file for a simulation.</summary>
    public static EconomyObjective? ReadOptionalObjective(string? path) => string.IsNullOrWhiteSpace(path)
        ? null : ReadObjective(File.ReadAllText(path));

    /// <summary>Writes only the objective, without scenarios or search parameters.</summary>
    public static string WriteObjective(EconomyObjective objective)
    {
        var document = JsonSerializer.SerializeToNode(new ObjectiveFile { Objective = objective }, JsonOptions)!.AsObject();
        document.Insert(0, "Schema", JsonValue.Create(ObjectiveSchema));
        return document.ToJsonString(JsonOptions);
    }

    /// <summary>Loads the one or two standalone scenario files selected for scoring or optimization.</summary>
    public static EconomyScenario[] ReadScenarios(IReadOnlyList<string> paths)
    {
        if (paths.Count is < 1 or > 2 || paths.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Select one or two scenario files.");
        }

        return paths.Select(path => ReadScenario(File.ReadAllText(path))).ToArray();
    }

    /// <summary>Writes a scenario with the required schema identifier.</summary>
    public static string WriteScenario(EconomyScenario scenario)
    {
        var document = JsonSerializer.SerializeToNode(scenario, JsonOptions)!.AsObject();
        document.Insert(0, "Schema", JsonValue.Create(ScenarioSchema));
        return document.ToJsonString(JsonOptions);
    }

    /// <summary>Checks the root schema and deserializes the payload, rejecting unknown fields.</summary>
    private static T Read<T>(string json, string schema) where T : class
    {
        if (JsonNode.Parse(json) is not JsonObject document ||
            document["Schema"] is not JsonValue value || !value.TryGetValue<string>(out var actual) || actual != schema)
        {
            throw new InvalidDataException($"Expected the schema {schema}.");
        }

        document.Remove("Schema");
        return document.Deserialize<T>(JsonOptions)
            ?? throw new InvalidDataException("Configuration is empty.");
    }

    /// <summary>Persisted objective; scenarios and search parameters are supplied by the caller.</summary>
    private sealed record ObjectiveFile
    {
        /// <summary>Gets the objective used to rate every selected scenario.</summary>
        public EconomyObjective Objective { get; init; } = new();
    }
}
