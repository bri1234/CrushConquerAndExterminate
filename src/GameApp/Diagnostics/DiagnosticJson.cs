/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Numerics;

namespace GameApp.Diagnostics;

/// <summary>Defines readable diagnostic JSON independently of save-game and network formats.</summary>
internal static class DiagnosticJson
{
    /// <summary>Gets camel-case JSON settings with named enums and numeric fixed-point values.</summary>
    internal static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>Builds shared serializer settings before concurrent HTTP requests begin.</summary>
    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        options.Converters.Add(new Fixed64Converter());
        return options;
    }

    /// <summary>Writes fixed-point values as decimal JSON numbers in world-pixel or scalar units.</summary>
    private sealed class Fixed64Converter : JsonConverter<Fixed64>
    {
        /// <inheritdoc/>
        public override Fixed64 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("The diagnostic API only exports observations.");

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, Fixed64 value, JsonSerializerOptions options) =>
            writer.WriteNumberValue((decimal)value.RawValue / Fixed64.OneRaw);
    }
}
