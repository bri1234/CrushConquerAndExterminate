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

namespace GameCoreLib.LevelFiles;

/// <summary>
/// Provides the strict JSON configuration used by CCE archive documents.
/// </summary>
internal static partial class GameLevelArchiveData
{
    /// <summary>
    /// Creates the strict, human-readable JSON configuration used by the CCE format.
    /// </summary>
    /// <remarks>
    /// The line ending is fixed because the indented writer would otherwise use the platform's
    /// <see cref="Environment.NewLine"/>. Match snapshots embed these documents and the state hash
    /// covers the snapshot bytes, so a Windows host and a Linux client would report different
    /// hashes for the same state.
    /// </remarks>
    /// <returns>The configured JSON serializer options.</returns>
    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            WriteIndented = true,
            NewLine = "\n",
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}

