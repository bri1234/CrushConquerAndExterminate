/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameRecordingLib;

/// <summary>Provides the shared JSON settings of every recording file.</summary>
public static class RecordingJson
{
    /// <summary>Gets the compact camel-case settings with geometry converters and named enums.</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>
    /// Serializes one value with its runtime type, so derived records keep all their properties.
    /// </summary>
    /// <param name="value">The value to serialize.</param>
    /// <returns>The compact JSON text.</returns>
    public static string Serialize(object value) => JsonSerializer.Serialize(value, value.GetType(), Options);

    /// <summary>Writes one value as a complete JSON file.</summary>
    /// <param name="path">The file to create or replace.</param>
    /// <param name="value">The value to serialize.</param>
    public static void WriteFile(string path, object value) => File.WriteAllText(path, Serialize(value));

    /// <summary>Converts an enumeration value to the camel-case name used in every file.</summary>
    /// <param name="value">The enumeration value.</param>
    /// <returns>The camel-case name, for example <c>deepWater</c>.</returns>
    public static string EnumName(Enum value) => JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    /// <summary>Creates the settings shared by every file.</summary>
    /// <returns>The configured serializer options.</returns>
    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,

            // Preserve non-ASCII names in recordings, which are never embedded in HTML.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        options.Converters.Add(new PointJsonConverter());
        options.Converters.Add(new RectangleJsonConverter());
        options.Converters.Add(new FixedVector2JsonConverter());
        return options;
    }

    /// <summary>Reads a JSON array with an exact number of numbers.</summary>
    /// <param name="reader">The reader positioned on the start of the array.</param>
    /// <param name="count">The expected number of elements.</param>
    /// <returns>The numbers in their order.</returns>
    private static double[] ReadNumbers(ref Utf8JsonReader reader, int count)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException($"Expected an array of {count} numbers.");
        }

        var values = new double[count];
        for (int index = 0; index < count; index++)
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.Number)
            {
                throw new JsonException($"Expected an array of {count} numbers.");
            }

            values[index] = reader.GetDouble();
        }

        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
        {
            throw new JsonException($"Expected an array of {count} numbers.");
        }

        return values;
    }

    /// <summary>Reads and writes a tile point as <c>[x, y]</c>.</summary>
    private sealed class PointJsonConverter : JsonConverter<Point>
    {
        /// <inheritdoc />
        public override Point Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            double[] values = ReadNumbers(ref reader, 2);
            return new Point((int)values[0], (int)values[1]);
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, Point value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(value.X);
            writer.WriteNumberValue(value.Y);
            writer.WriteEndArray();
        }
    }

    /// <summary>Reads and writes a tile rectangle as <c>[x, y, width, height]</c>.</summary>
    private sealed class RectangleJsonConverter : JsonConverter<Rectangle>
    {
        /// <inheritdoc />
        public override Rectangle Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            double[] values = ReadNumbers(ref reader, 4);
            return new Rectangle((int)values[0], (int)values[1], (int)values[2], (int)values[3]);
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, Rectangle value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(value.X);
            writer.WriteNumberValue(value.Y);
            writer.WriteNumberValue(value.Width);
            writer.WriteNumberValue(value.Height);
            writer.WriteEndArray();
        }
    }

    /// <summary>Reads and writes a world position as <c>[x, y]</c> in pixels, rounded to two decimals.</summary>
    private sealed class FixedVector2JsonConverter : JsonConverter<FixedVector2>
    {
        /// <inheritdoc />
        public override FixedVector2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            double[] values = ReadNumbers(ref reader, 2);
            return FixedVector2.FromRaw((long)(values[0] * Fixed64.OneRaw), (long)(values[1] * Fixed64.OneRaw));
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, FixedVector2 value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(Math.Round(value.X.RawValue / (double)Fixed64.OneRaw, 2));
            writer.WriteNumberValue(Math.Round(value.Y.RawValue / (double)Fixed64.OneRaw, 2));
            writer.WriteEndArray();
        }
    }
}
