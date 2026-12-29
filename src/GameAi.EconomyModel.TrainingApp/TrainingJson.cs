using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Shares immutable JSON settings while preserving each command's enum and unknown-property contract.</summary>
internal static class TrainingJson
{
    /// <summary>Gets strict configuration settings with numeric enum values.</summary>
    internal static JsonSerializerOptions Strict { get; } = Create(strict: true, stringEnums: false);

    /// <summary>Gets strict configuration settings with named enum values.</summary>
    internal static JsonSerializerOptions StrictWithEnums { get; } = Create(strict: true, stringEnums: true);

    /// <summary>Gets report settings that tolerate additional properties and retain numeric enums.</summary>
    internal static JsonSerializerOptions Reports { get; } = Create(strict: false, stringEnums: false);

    /// <summary>Gets report settings that tolerate additional properties and use named enums.</summary>
    internal static JsonSerializerOptions ReportsWithEnums { get; } = Create(strict: false, stringEnums: true);

    /// <summary>Gets compact strict settings for commands that also write one JSON object per trace line.</summary>
    internal static JsonSerializerOptions CompactStrictWithEnums { get; } =
        Create(strict: true, stringEnums: true, indented: false);

    /// <summary>Gets compact tolerant settings for retained diagnostic reports.</summary>
    internal static JsonSerializerOptions CompactReportsWithEnums { get; } =
        Create(strict: false, stringEnums: true, indented: false);

    /// <summary>Writes an artifact using the caller's established serialization contract.</summary>
    internal static void Write<T>(string directory, string name, T value, JsonSerializerOptions options) =>
        File.WriteAllText(Path.Combine(directory, name), JsonSerializer.Serialize(value, options));

    /// <summary>Creates read-only settings so one command cannot change another command's JSON contract.</summary>
    private static JsonSerializerOptions Create(bool strict, bool stringEnums, bool indented = true)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = indented,
            UnmappedMemberHandling = strict ? JsonUnmappedMemberHandling.Disallow : JsonUnmappedMemberHandling.Skip,
        };
        if (stringEnums)
        {
            options.Converters.Add(new JsonStringEnumConverter());
        }

        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
