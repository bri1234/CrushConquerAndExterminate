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

using GameAssetConversionLib;
using GameCoreLib.Helper;
using GameCoreLib.Map;
using GameMapGenerationLib.Conversion;

namespace GameHeadlessApp;

/// <summary>
/// Reads multiplayer maps from an original installation without creating GPU resources.
/// </summary>
/// <remarks>
/// Imports stay in memory. Missions use the prefix <c>SP_</c> and are converted on demand.
/// A listed mission can still be rejected if no suitable starting layout is available.
/// </remarks>
internal sealed class HeadlessMapCatalog
{
    /// <summary>The name prefix of converted singleplayer missions, as in the game's lobby.</summary>
    internal const string SingleplayerMapNamePrefix = "SP_";

    private readonly IReadOnlyList<string> _levelPaths;
    private readonly int _multiplayerMapCount;

    /// <summary>Gets the available map names in stable selection order.</summary>
    internal IReadOnlyList<string> MapNames
    {
        get;
    }

    /// <summary>
    /// Creates a catalog over the multiplayer and singleplayer levels of one installation.
    /// </summary>
    /// <param name="multiplayerLevelPaths">The original multiplayer level paths in selection order.</param>
    /// <param name="singleplayerLevelPaths">The original singleplayer level paths in selection order.</param>
    private HeadlessMapCatalog(IReadOnlyList<string> multiplayerLevelPaths,
        IReadOnlyList<string> singleplayerLevelPaths)
    {
        ArgumentNullException.ThrowIfNull(multiplayerLevelPaths);
        ArgumentNullException.ThrowIfNull(singleplayerLevelPaths);
        _levelPaths = [.. multiplayerLevelPaths, .. singleplayerLevelPaths];
        _multiplayerMapCount = multiplayerLevelPaths.Count;

        var names = new List<string>();
        foreach (string path in multiplayerLevelPaths)
        {
            names.Add(Path.GetFileNameWithoutExtension(path).ToUpperInvariant());
        }

        foreach (string path in singleplayerLevelPaths)
        {
            names.Add(SingleplayerMapNamePrefix + Path.GetFileNameWithoutExtension(path).ToUpperInvariant());
        }

        MapNames = names;
    }

    /// <summary>
    /// Opens the maps of one KKND2 installation directory.
    /// </summary>
    /// <param name="installationDirectory">The KKND2 installation directory.</param>
    /// <returns>The catalog of available maps.</returns>
    internal static HeadlessMapCatalog Open(string installationDirectory)
    {
        Kknd2Installation installation = Kknd2Installation.Resolve(installationDirectory);
        return new HeadlessMapCatalog(installation.MultiplayerLevelPaths, installation.SingleplayerLevelPaths);
    }

    /// <summary>
    /// Imports one map into a playable level and converts a singleplayer mission.
    /// </summary>
    /// <param name="mapName">The case-insensitive map name, or <see langword="null"/> for the first map.</param>
    /// <returns>The selected map name and its imported level.</returns>
    /// <exception cref="ArgumentException">The map is unknown, or the converter rejects the mission.</exception>
    internal (string Name, GameLevel Level) Load(string? mapName)
    {
        int index = 0;
        if (mapName is not null)
        {
            index = -1;
            for (int position = 0; position < MapNames.Count; position++)
            {
                if (string.Equals(MapNames[position], mapName, StringComparison.OrdinalIgnoreCase))
                {
                    index = position;
                    break;
                }
            }

            if (index < 0)
            {
                throw new ArgumentException(
                    $"The map '{mapName}' is unavailable. Use --list-maps to see the available maps.");
            }
        }

        ImportedGameLevelData imported = ImportHelper.ImportKkndLevelData(_levelPaths[index]);
        if (index < _multiplayerMapCount)
        {
            return (MapNames[index], imported.Level);
        }

        // The source key is the file name as the lobby passes it, so that the layout and the entity
        // identifiers equal those of the game.
        string sourceName = Path.GetFileNameWithoutExtension(_levelPaths[index]);
        if (!SingleplayerMultiplayerMapConverter.TryConvert(imported, sourceName,
                out ImportedGameLevelData? converted, out string rejectionReason))
        {
            throw new ArgumentException($"The map '{MapNames[index]}' is unavailable: {rejectionReason}.");
        }

        return (MapNames[index], converted.Level);
    }
}
