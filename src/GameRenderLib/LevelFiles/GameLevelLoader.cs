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

using System.IO.Compression;
using System.Text.Json;
using Microsoft.Xna.Framework.Graphics;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Render;

namespace GameCoreLib.LevelFiles;

/// <summary>
/// Loads renderable game levels from ZIP-based <c>.cce</c> archives.
/// </summary>
/// <remarks>
/// Loading creates a GPU texture and must run on a thread on which MonoGame graphics access is permitted.
/// </remarks>
public static class GameLevelLoader
{
    /// <summary>
    /// The maximum permitted uncompressed size of <c>manifest.json</c>.
    /// </summary>
    private const long MaximumManifestSize = 64 * 1024;

    /// <summary>
    /// The maximum permitted uncompressed size of <c>level.json</c>.
    /// </summary>
    private const long MaximumLevelDocumentSize = 512L * 1024 * 1024;

    /// <summary>
    /// The maximum permitted uncompressed size of <c>tileset.png</c>.
    /// </summary>
    private const long MaximumTilesetFileSize = 512L * 1024 * 1024;

    /// <summary>
    /// Loads a CCE game-level file and creates its tileset on the supplied graphics device.
    /// The returned level owns the loaded tileset and must be disposed by the caller.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create the tileset texture.</param>
    /// <param name="filePath">The source path with a <c>.cce</c> extension.</param>
    /// <returns>A renderable level that owns its tileset texture.</returns>
    public static RenderableLevel Load(GraphicsDevice graphicsDevice, string filePath)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        string fullPath = GameLevelFileFormat.ValidateFilePath(filePath);

        using var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.SequentialScan);
        return Load(graphicsDevice, stream);
    }

    /// <summary>
    /// Loads a CCE game-level archive from a stream and creates its tileset on the supplied graphics device.
    /// The source stream remains open. The returned level owns the loaded tileset and must be disposed by the caller.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create the tileset texture.</param>
    /// <param name="source">The readable source stream positioned at the CCE archive.</param>
    /// <returns>A renderable level that owns its tileset texture.</returns>
    public static RenderableLevel Load(GraphicsDevice graphicsDevice, Stream source)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(source);

        if (!source.CanRead)
        {
            throw new ArgumentException("The source stream must be readable.", nameof(source));
        }

        if (source.CanSeek)
        {
            return LoadSeekableStream(graphicsDevice, source);
        }

        using var bufferedSource = new MemoryStream();
        source.CopyTo(bufferedSource);
        bufferedSource.Position = 0;
        return LoadSeekableStream(graphicsDevice, bufferedSource);
    }

    /// <summary>
    /// Reads and validates a CCE archive from a seekable stream and constructs the renderable level.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create the tileset texture.</param>
    /// <param name="source">The readable, seekable stream containing the archive.</param>
    /// <returns>A renderable level that owns the newly loaded tileset.</returns>
    private static RenderableLevel LoadSeekableStream(GraphicsDevice graphicsDevice, Stream source)
    {
        using var archive = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);

        ZipArchiveEntry manifestEntry = GetRequiredEntry(
            archive,
            GameLevelFileFormat.ManifestEntryName,
            MaximumManifestSize);
        ManifestDocument manifest = ReadJsonEntry<ManifestDocument>(manifestEntry);
        int tilesetTileCount = ValidateManifest(manifest);

        ZipArchiveEntry levelEntry = GetRequiredEntry(
            archive,
            GameLevelFileFormat.LevelEntryName,
            MaximumLevelDocumentSize);
        LevelDocument levelDocument = ReadJsonEntry<LevelDocument>(levelEntry);
        GameLevel level = GameLevelArchiveData.CreateGameLevel(levelDocument, tilesetTileCount);

        ZipArchiveEntry tilesetEntry = GetRequiredEntry(
            archive,
            GameLevelFileFormat.TilesetEntryName,
            MaximumTilesetFileSize);

        Texture2D tileset;
        using (Stream tilesetStream = tilesetEntry.Open())
        {
            tileset = Texture2D.FromStream(graphicsDevice, tilesetStream);
        }

        try
        {
            if (tileset.Width != manifest.TilesetWidth ||
                tileset.Height != manifest.TilesetHeight)
            {
                throw new InvalidDataException(
                    $"The tileset PNG dimensions {tileset.Width}x{tileset.Height} do not match " +
                    $"the manifest dimensions {manifest.TilesetWidth}x{manifest.TilesetHeight}.");
            }

            return new RenderableLevel(level, tileset, ownsTileset: true);
        }
        catch
        {
            tileset.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Finds one required ZIP entry and validates its uncompressed size.
    /// </summary>
    /// <param name="archive">The archive to search.</param>
    /// <param name="entryName">The exact, case-sensitive entry name.</param>
    /// <param name="maximumSize">The largest accepted uncompressed size in bytes.</param>
    /// <returns>The single matching archive entry.</returns>
    private static ZipArchiveEntry GetRequiredEntry(
        ZipArchive archive,
        string entryName,
        long maximumSize)
    {
        ZipArchiveEntry? entry = null;
        foreach (ZipArchiveEntry candidate in archive.Entries)
        {
            if (!string.Equals(candidate.FullName, entryName, StringComparison.Ordinal))
            {
                continue;
            }

            if (entry is not null)
            {
                throw new InvalidDataException($"The CCE archive must contain exactly one '{entryName}' entry.");
            }

            entry = candidate;
        }

        if (entry is null)
        {
            throw new InvalidDataException(
                $"The CCE archive must contain exactly one '{entryName}' entry.");
        }

        if (entry.Length <= 0 || entry.Length > maximumSize)
        {
            throw new InvalidDataException(
                $"The archive entry '{entryName}' has an invalid uncompressed size of {entry.Length} bytes.");
        }

        return entry;
    }

    /// <summary>
    /// Deserializes and validates the JSON syntax of an archive entry.
    /// </summary>
    /// <typeparam name="T">The document type represented by the JSON data.</typeparam>
    /// <param name="entry">The JSON archive entry to read.</param>
    /// <returns>The deserialized document.</returns>
    private static T ReadJsonEntry<T>(ZipArchiveEntry entry)
    {
        try
        {
            using Stream stream = entry.Open();
            return JsonSerializer.Deserialize<T>(stream, GameLevelArchiveData.JsonOptions)
                ?? throw new InvalidDataException($"The archive entry '{entry.FullName}' is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"The archive entry '{entry.FullName}' does not contain valid CCE JSON data.",
                exception);
        }
    }

    /// <summary>
    /// Validates the archive identity, version, entry names, and tileset geometry.
    /// </summary>
    /// <param name="manifest">The manifest read from the archive.</param>
    /// <returns>The number of 32-by-32 tiles contained in the declared tileset.</returns>
    private static int ValidateManifest(ManifestDocument manifest)
    {
        if (!string.Equals(
                manifest.Format,
                GameLevelFileFormat.FormatIdentifier,
                StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Unknown CCE format identifier '{manifest.Format}'.");
        }

        if (manifest.Version != GameLevelFileFormat.CurrentVersion)
        {
            throw new NotSupportedException(
                $"CCE format version {manifest.Version} is not supported. " +
                $"Supported version: {GameLevelFileFormat.CurrentVersion}.");
        }

        if (!string.Equals(manifest.Level, GameLevelFileFormat.LevelEntryName, StringComparison.Ordinal) ||
            !string.Equals(manifest.Tileset, GameLevelFileFormat.TilesetEntryName, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The manifest references unsupported archive entry names.");
        }

        if (manifest.TileWidth != MapTile.WidthInPixels ||
            manifest.TileHeight != MapTile.HeightInPixels)
        {
            throw new NotSupportedException(
                $"The level uses {manifest.TileWidth}x{manifest.TileHeight} pixel tiles; " +
                $"{MapTile.WidthInPixels}x{MapTile.HeightInPixels} pixels are supported.");
        }

        if (manifest.TilesetWidth <= 0 ||
            manifest.TilesetHeight <= 0 ||
            manifest.TilesetWidth % MapTile.WidthInPixels != 0 ||
            manifest.TilesetHeight % MapTile.HeightInPixels != 0)
        {
            throw new InvalidDataException(
                "The manifest contains invalid tileset dimensions.");
        }

        try
        {
            return checked(
                manifest.TilesetWidth / MapTile.WidthInPixels *
                (manifest.TilesetHeight / MapTile.HeightInPixels));
        }
        catch (OverflowException exception)
        {
            throw new InvalidDataException("The manifest tileset dimensions are too large.", exception);
        }
    }
}
