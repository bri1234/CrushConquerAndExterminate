using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.Game;

/// <summary>Serializes explicit AI save contracts, including exact fixed-point positions, without live world references.</summary>
public static class AiStateJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new FixedNumberConverter() },
    };

    /// <summary>Creates a detached JSON value for a deliberately selected state contract.</summary>
    public static JsonElement Write<T>(T value) => JsonSerializer.SerializeToElement(value, Options);

    /// <summary>Rejects missing or incompatible state instead of silently starting a fresh controller.</summary>
    public static T Read<T>(JsonElement value) => value.Deserialize<T>(Options)
        ?? throw new InvalidDataException("Missing AI save state.");

    /// <summary>Preserves the raw deterministic number rather than its presentation conversion.</summary>
    private sealed class FixedNumberConverter : JsonConverter<Fixed64>
    {
        /// <inheritdoc/>
        public override Fixed64 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => Fixed64.FromRaw(reader.GetInt64());
        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, Fixed64 value, JsonSerializerOptions options) => writer.WriteNumberValue(value.RawValue);
    }
}
