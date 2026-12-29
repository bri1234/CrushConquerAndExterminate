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

using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Headless;

namespace GameHeadlessApp;

/// <summary>Serializes the stable machine-readable representation of a headless result.</summary>
internal static class HeadlessResultJson
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    /// <summary>
    /// Serializes one final match result as a single JSON object.
    /// </summary>
    /// <param name="result">The result to serialize.</param>
    /// <returns>The compact JSON representation.</returns>
    internal static string Serialize(HeadlessMatchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.Serialize(result, Options);
    }

    /// <summary>
    /// Creates the invariant JSON settings shared by every result.
    /// </summary>
    /// <returns>The configured serializer options.</returns>
    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
