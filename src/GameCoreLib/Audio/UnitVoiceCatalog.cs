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

using System.Diagnostics.CodeAnalysis;

namespace GameCoreLib.Audio;

/// <summary>
/// Provides the voice profile of every entity definition that answers its player.
/// </summary>
public static class UnitVoiceCatalog
{
    private static readonly Dictionary<int, UnitVoiceProfile> ProfilesById =
        UnitVoiceData.Create().ToDictionary(profile => profile.DefinitionId);

    /// <summary>Gets the number of definitions with a spoken response.</summary>
    public static int Count => ProfilesById.Count;

    /// <summary>
    /// Tries to get the voice profile of one entity definition.
    /// </summary>
    /// <param name="definitionId">The stable entity-definition identifier.</param>
    /// <param name="profile">Receives the matching profile.</param>
    /// <returns>Whether the definition answers its player at all.</returns>
    public static bool TryGet(
        int definitionId,
        [NotNullWhen(true)] out UnitVoiceProfile? profile) =>
        ProfilesById.TryGetValue(definitionId, out profile);
}
