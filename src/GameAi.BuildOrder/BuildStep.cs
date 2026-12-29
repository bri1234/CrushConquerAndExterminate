using System.Text.Json.Serialization;

namespace GameAi.BuildOrder;

/// <summary>Kind of one resolved build-order entry.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BuildStepKind>))]
public enum BuildStepKind : byte
{
    Wait, Building, Unit, Extractor, Upgrade, Credit, Limit
}

/// <summary>
/// One resolved build-order entry. The value is a faction-specific definition identifier for steps,
/// the new parameter value for parameter entries, and unused for <see cref="BuildStepKind.Wait"/>.
/// TargetCount is an explicit total count or upgrade level; zero uses the next occurrence or level.
/// Buildings is the number of buildings an upgrade brings to its level; it is one for every other entry.
/// </summary>
public readonly record struct BuildStep(BuildStepKind Kind, int Value, int TargetCount = 0, int Buildings = 1)
{
    /// <summary>Whether the entry is a step that builds, produces or upgrades something.</summary>
    [JsonIgnore]
    public bool IsStep => Kind is BuildStepKind.Building or BuildStepKind.Unit or BuildStepKind.Extractor or BuildStepKind.Upgrade;

    /// <summary>Whether the entry changes a parameter for the following steps.</summary>
    [JsonIgnore]
    public bool IsParameter => Kind is BuildStepKind.Credit or BuildStepKind.Limit;
}
