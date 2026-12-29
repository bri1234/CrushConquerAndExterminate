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
using Microsoft.Xna.Framework;

namespace GameReviewLib.Triggers;

/// <summary>Reads the values of recorded decisions and AI state entries.</summary>
/// <remarks>
/// A value read from a file is a <see cref="JsonElement"/>; a value a test passes directly keeps its own type.
/// </remarks>
internal static class RecordedValues
{
    /// <summary>Reads a text value.</summary>
    /// <param name="values">The recorded values.</param>
    /// <param name="key">The value name.</param>
    /// <returns>The text, or <see langword="null"/> when missing.</returns>
    internal static string? GetString(IReadOnlyDictionary<string, object?> values, string key) =>
        values.GetValueOrDefault(key) switch
        {
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            string text => text,
            Guid id => id.ToString(),
            _ => null,
        };

    /// <summary>Reads a numeric value.</summary>
    /// <param name="values">The recorded values.</param>
    /// <param name="key">The value name.</param>
    /// <returns>The number, or <see langword="null"/> when missing.</returns>
    internal static double? GetNumber(IReadOnlyDictionary<string, object?> values, string key) =>
        values.GetValueOrDefault(key) switch
        {
            JsonElement { ValueKind: JsonValueKind.Number } element => element.GetDouble(),
            int number => number,
            double number => number,
            _ => null,
        };

    /// <summary>Reads a tile value.</summary>
    /// <param name="values">The recorded values.</param>
    /// <param name="key">The value name.</param>
    /// <returns>The tile, or <see langword="null"/> when missing.</returns>
    internal static Point? GetTile(IReadOnlyDictionary<string, object?> values, string key) =>
        values.GetValueOrDefault(key) switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } element when element.GetArrayLength() == 2 =>
                new Point(element[0].GetInt32(), element[1].GetInt32()),
            Point tile => tile,
            _ => null,
        };

    /// <summary>Reads a list of identifiers.</summary>
    /// <param name="values">The recorded values.</param>
    /// <param name="key">The value name.</param>
    /// <returns>The identifiers, or <see langword="null"/> when missing.</returns>
    internal static IReadOnlyList<Guid>? GetIds(IReadOnlyDictionary<string, object?> values, string key) =>
        values.GetValueOrDefault(key) switch
        {
            JsonElement { ValueKind: JsonValueKind.Array } element =>
                [.. element.EnumerateArray().Select(item => item.GetGuid())],
            IEnumerable<Guid> ids => [.. ids],
            _ => null,
        };

    /// <summary>Formats an optional tile.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>The text.</returns>
    internal static string FormatTile(Point? tile) =>
        tile is Point value ? EconomyTriggers.Format(value) : "an unknown tile";
}
