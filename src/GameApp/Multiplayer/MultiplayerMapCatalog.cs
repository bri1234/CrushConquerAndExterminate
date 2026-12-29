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

using GameCoreLib.LevelFiles;
using GameCoreLib.Render;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Owns all multiplayer maps loaded for the active lobby.
/// </summary>
internal sealed class MultiplayerMapCatalog : IDisposable
{
    private readonly IReadOnlyList<string> _mapNames;
    private readonly IReadOnlyList<MultiplayerMapIdentity> _mapIdentities;
    private readonly List<RenderableLevel> _levels;
    private bool _isDisposed;

    /// <summary>Gets the loaded map names in stable selection order.</summary>
    internal IReadOnlyList<string> MapNames => _mapNames;

    /// <summary>Gets the loaded map identities in stable selection order.</summary>
    internal IReadOnlyList<MultiplayerMapIdentity> MapIdentities => _mapIdentities;

    /// <summary>
    /// Gets a loaded multiplayer map by its selection name.
    /// </summary>
    /// <param name="mapName">The case-insensitive map selection name.</param>
    /// <returns>The matching loaded map, or <see langword="null"/> when it is unavailable.</returns>
    internal RenderableLevel? FindMap(string mapName)
    {
        for (int index = 0; index < _mapNames.Count; index++)
        {
            if (string.Equals(_mapNames[index], mapName, StringComparison.OrdinalIgnoreCase))
            {
                return _levels[index];
            }
        }

        return null;
    }

    /// <summary>
    /// Creates a catalog that owns the supplied renderable levels.
    /// </summary>
    /// <param name="mapNames">The map names in selection order.</param>
    /// <param name="levels">The loaded levels owned by the catalog.</param>
    private MultiplayerMapCatalog(
        IReadOnlyList<string> mapNames,
        IReadOnlyList<MultiplayerMapIdentity> mapIdentities,
        List<RenderableLevel> levels)
    {
        _mapNames = mapNames;
        _mapIdentities = mapIdentities;
        _levels = levels;
    }

    /// <summary>
    /// Loads every CCE map in a directory in case-insensitive file-name order.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to load map tilesets.</param>
    /// <param name="directoryPath">The directory containing multiplayer CCE files.</param>
    /// <returns>A catalog owning all loaded maps.</returns>
    internal static MultiplayerMapCatalog Load(GraphicsDevice graphicsDevice, string directoryPath)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);

        string fullDirectoryPath = Path.GetFullPath(directoryPath);
        string[] mapPaths = Directory
            .EnumerateFiles(fullDirectoryPath, "*", SearchOption.TopDirectoryOnly)
            .Where(path => string.Equals(
                Path.GetExtension(path),
                GameLevelFileFormat.FileExtension,
                StringComparison.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (mapPaths.Length == 0)
        {
            throw new FileNotFoundException(
                $"No multiplayer maps were found in '{fullDirectoryPath}'.");
        }

        string[] mapNames = mapPaths
            .Select(path => Path.GetFileNameWithoutExtension(path).ToUpperInvariant())
            .ToArray();
        if (mapNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != mapNames.Length)
        {
            throw new InvalidDataException(
                $"The multiplayer map directory '{fullDirectoryPath}' contains duplicate map names.");
        }

        var levels = new List<RenderableLevel>(mapPaths.Length);
        try
        {
            var mapIdentities = new MultiplayerMapIdentity[mapPaths.Length];
            for (int index = 0; index < mapPaths.Length; index++)
            {
                string mapPath = mapPaths[index];
                using (var stream = File.OpenRead(mapPath))
                {
                    mapIdentities[index] = new MultiplayerMapIdentity(
                        mapNames[index],
                        MultiplayerMapFingerprint.Compute(stream));
                }

                levels.Add(GameLevelLoader.Load(graphicsDevice, mapPath));
            }

            return new MultiplayerMapCatalog(mapNames, mapIdentities, levels);
        }
        catch
        {
            foreach (RenderableLevel level in levels)
            {
                level.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Loads fresh mutable levels from startup-loaded CCE archive bytes.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create map tilesets.</param>
    /// <param name="archives">The in-memory map archives to load.</param>
    /// <returns>A catalog owning all newly loaded maps.</returns>
    internal static MultiplayerMapCatalog Load(
        GraphicsDevice graphicsDevice,
        IReadOnlyList<MultiplayerMapArchive> archives)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(archives);
        if (archives.Count == 0)
        {
            throw new FileNotFoundException("No multiplayer maps are loaded.");
        }

        string[] mapNames = archives.Select(archive => archive.Name).ToArray();
        if (mapNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != mapNames.Length)
        {
            throw new InvalidDataException("The in-memory multiplayer maps contain duplicate names.");
        }

        var levels = new List<RenderableLevel>(archives.Count);
        try
        {
            var mapIdentities = new MultiplayerMapIdentity[archives.Count];
            for (int index = 0; index < archives.Count; index++)
            {
                MultiplayerMapArchive archive = archives[index];
                using Stream stream = archive.OpenRead();
                mapIdentities[index] = new MultiplayerMapIdentity(
                    archive.Name,
                    MultiplayerMapFingerprint.Compute(stream));
                stream.Position = 0;
                RenderableLevel level = GameLevelLoader.Load(graphicsDevice, stream);
                level.DefaultStyle = archive.DefaultStyle;
                levels.Add(level);
            }

            return new MultiplayerMapCatalog(mapNames, mapIdentities, levels);
        }
        catch
        {
            foreach (RenderableLevel level in levels)
            {
                level.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Releases the tilesets owned by all loaded multiplayer maps.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        foreach (RenderableLevel level in _levels)
        {
            level.Dispose();
        }

        _isDisposed = true;
    }
}
