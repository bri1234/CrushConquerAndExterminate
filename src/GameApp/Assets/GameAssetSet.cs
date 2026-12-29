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

using GameApp.Multiplayer;
using GameApp.Application;
using Microsoft.Extensions.Logging;
using GameApp.Audio;
using GameCoreLib.LevelFiles;
using GameCoreLib.Render;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Assets;

/// <summary>
/// Owns the audio and in-memory map archives used by one asset source.
/// </summary>
internal sealed class GameAssetSet : IDisposable
{
    private readonly IReadOnlyList<MultiplayerMapArchive> _multiplayerMaps;
    private bool _isDisposed;

    /// <summary>Gets the project effects and localized recordings.</summary>
    internal GameSoundArchive Sounds
    {
        get;
    }

    /// <summary>Gets the source description displayed in status messages.</summary>
    internal string SourceDescription
    {
        get;
    }

    /// <summary>Gets multiplayer map names in the same order as a newly created map catalog.</summary>
    internal IReadOnlyList<string> MultiplayerMapNames =>
        _multiplayerMaps.Select(map => map.Name).ToArray();

    /// <summary>
    /// Creates an owned coherent runtime asset set.
    /// </summary>
    /// <param name="sourceDescription">The human-readable source description.</param>
    /// <param name="sounds">Shared effects and localized voices.</param>
    /// <param name="multiplayerMaps">The in-memory multiplayer map archives.</param>
    internal GameAssetSet(
        string sourceDescription,
        GameSoundArchive sounds,
        IReadOnlyList<MultiplayerMapArchive> multiplayerMaps)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDescription);
        ArgumentNullException.ThrowIfNull(sounds);
        ArgumentNullException.ThrowIfNull(multiplayerMaps);
        SourceDescription = sourceDescription;
        Sounds = sounds;
        _multiplayerMaps = multiplayerMaps;
    }

    /// <summary>
    /// Validates native maps on the thread owning the graphics device.
    /// </summary>
    /// <param name="graphicsDevice">The device the textures are created on.</param>
    /// <param name="data">The converted assets of the background loading phase.</param>
    /// <returns>The owned runtime asset set.</returns>
    /// <param name="logger">Reports optional files rejected by the level loader.</param>
    internal static GameAssetSet Create(GraphicsDevice graphicsDevice, GameAssetData data, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(data);

        var maps = new List<MultiplayerMapArchive>();
        foreach (MultiplayerMapArchive archive in data.MultiplayerMaps)
        {
            if (archive.IsLocal)
            {
                try
                {
                    using Stream stream = archive.OpenRead();
                    using RenderableLevel validationLevel = GameLevelLoader.Load(graphicsDevice, stream);
                }
                catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
                {
                    logger.LogWarning(exception, "Ignoring invalid local map {Name}", archive.Name);
                    continue;
                }
            }

            maps.Add(archive);
        }

        return new GameAssetSet(data.SourceDescription, data.Sounds, maps.AsReadOnly());
    }

    /// <summary>
    /// Creates fresh mutable runtime maps from the startup-loaded archive bytes.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create map tilesets.</param>
    /// <returns>A catalog that owns the fresh maps.</returns>
    internal MultiplayerMapCatalog CreateMultiplayerMaps(GraphicsDevice graphicsDevice)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return MultiplayerMapCatalog.Load(graphicsDevice, _multiplayerMaps);
    }

    /// <summary>
    /// Prevents further map creation from a retired asset set.
    /// </summary>
    public void Dispose() => _isDisposed = true;
}
