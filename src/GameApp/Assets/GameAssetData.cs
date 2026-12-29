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

using GameApp.Audio;
using GameApp.Multiplayer;

namespace GameApp.Assets;

/// <summary>
/// Contains every converted asset that one source produces without a graphics device.
/// </summary>
/// <remarks>
/// This is the result of the background loading phase. Creating the runtime textures from it
/// is the separate main-thread phase performed by <see cref="GameAssetSet.Create"/>.
/// </remarks>
internal sealed class GameAssetData
{
    /// <summary>Gets the human-readable source description.</summary>
    internal string SourceDescription
    {
        get;
    }

    /// <summary>Gets the project effects and localized recordings.</summary>
    internal GameSoundArchive Sounds
    {
        get;
    }

    /// <summary>Gets the converted multiplayer map archives in selection order.</summary>
    internal IReadOnlyList<MultiplayerMapArchive> MultiplayerMaps
    {
        get;
    }

    /// <summary>
    /// Creates one complete converted asset payload.
    /// </summary>
    /// <param name="sourceDescription">The human-readable source description.</param>
    /// <param name="sounds">The project effects and localized voice recordings.</param>
    /// <param name="multiplayerMaps">The converted multiplayer map archives.</param>
    internal GameAssetData(
        string sourceDescription,
        GameSoundArchive sounds,
        IReadOnlyList<MultiplayerMapArchive> multiplayerMaps)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDescription);
        ArgumentNullException.ThrowIfNull(sounds);
        ArgumentNullException.ThrowIfNull(multiplayerMaps);
        SourceDescription = sourceDescription;
        Sounds = sounds;
        MultiplayerMaps = multiplayerMaps;
    }
}
