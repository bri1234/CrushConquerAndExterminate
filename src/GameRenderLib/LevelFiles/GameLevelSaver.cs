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
using GameCoreLib.Helper;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.LevelFiles;

/// <summary>
/// Saves portable game levels as ZIP-based <c>.cce</c> archives.
/// </summary>
/// <remarks>
/// Saving reads the tileset from the GPU and must run on a thread on which MonoGame graphics access is permitted.
/// The supplied level and texture remain owned by the caller.
/// </remarks>
public static class GameLevelSaver
{
    /// <summary>
    /// Saves a renderable level and its tileset to a CCE game-level file.
    /// Existing files are replaced only after the new archive was written successfully.
    /// </summary>
    /// <param name="filePath">The destination path with a <c>.cce</c> extension.</param>
    /// <param name="renderableLevel">The level and tileset to save.</param>
    public static void Save(string filePath, RenderableLevel renderableLevel)
    {
        ArgumentNullException.ThrowIfNull(renderableLevel);
        Save(filePath, renderableLevel.Level, renderableLevel.Tileset);
    }

    /// <summary>
    /// Saves level data and a tileset to a CCE game-level file.
    /// Existing files are replaced only after the new archive was written successfully.
    /// </summary>
    /// <param name="filePath">The destination path with a <c>.cce</c> extension.</param>
    /// <param name="level">The level data to save.</param>
    /// <param name="tileset">The texture atlas referenced by the map tile identifiers.</param>
    public static void Save(string filePath, GameLevel level, Texture2D tileset)
    {
        string fullPath = GameLevelFileFormat.ValidateFilePath(filePath);
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(tileset);

        SaveFile(fullPath, stream => Save(stream, level, tileset));
    }

    /// <summary>
    /// Saves imported level data and its CPU-side tileset to a CCE game-level file.
    /// Existing files are replaced only after the new archive was written successfully.
    /// </summary>
    /// <param name="filePath">The destination path with a <c>.cce</c> extension.</param>
    /// <param name="importedLevel">The imported level and RGBA tileset data.</param>
    /// <param name="overwrite">Whether an existing destination may be replaced.</param>
    public static void Save(string filePath, ImportedGameLevelData importedLevel, bool overwrite = true)
    {
        string fullPath = GameLevelFileFormat.ValidateFilePath(filePath);
        ArgumentNullException.ThrowIfNull(importedLevel);

        SaveFile(fullPath, stream => Save(stream, importedLevel), overwrite);
    }

    /// <summary>
    /// Writes a CCE file to a temporary sibling and atomically replaces the destination.
    /// </summary>
    /// <param name="fullPath">The validated absolute destination path.</param>
    /// <param name="writeArchive">The operation that writes the archive to the temporary stream.</param>
    /// <param name="overwrite">Whether to replace an existing destination.</param>
    private static void SaveFile(string fullPath, Action<Stream> writeArchive, bool overwrite = true)
    {
        ArgumentNullException.ThrowIfNull(writeArchive);

        string directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("The destination path has no parent directory.", nameof(fullPath));
        string temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            using (var stream = new FileStream(
                       temporaryPath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 81920,
                       FileOptions.SequentialScan))
            {
                writeArchive(stream);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, fullPath, overwrite);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    /// <summary>
    /// Writes a renderable level and its tileset as a CCE archive to a stream.
    /// The destination stream remains open.
    /// </summary>
    /// <param name="destination">The writable destination stream.</param>
    /// <param name="renderableLevel">The level and tileset to save.</param>
    public static void Save(Stream destination, RenderableLevel renderableLevel)
    {
        ArgumentNullException.ThrowIfNull(renderableLevel);
        Save(destination, renderableLevel.Level, renderableLevel.Tileset);
    }

    /// <summary>
    /// Writes level data and a tileset as a CCE archive to a stream.
    /// The destination stream remains open.
    /// </summary>
    /// <param name="destination">The writable destination stream.</param>
    /// <param name="level">The level data to save.</param>
    /// <param name="tileset">The texture atlas referenced by the map tile identifiers.</param>
    public static void Save(Stream destination, GameLevel level, Texture2D tileset)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(tileset);

        ObjectDisposedException.ThrowIf(tileset.IsDisposed, tileset);

        WriteArchive(
            destination,
            level,
            tileset.Width,
            tileset.Height,
            tilesetStream => tileset.SaveAsPng(tilesetStream, tileset.Width, tileset.Height));
    }

    /// <summary>
    /// Writes imported level data and its CPU-side tileset as a CCE archive to a stream.
    /// The destination stream remains open.
    /// </summary>
    /// <param name="destination">The writable destination stream.</param>
    /// <param name="importedLevel">The imported level and RGBA tileset data.</param>
    public static void Save(Stream destination, ImportedGameLevelData importedLevel)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(importedLevel);

        WriteArchive(
            destination,
            importedLevel.Level,
            importedLevel.TilesetWidth,
            importedLevel.TilesetHeight,
            tilesetStream =>
            {
                byte[] pngData = PngWriter.WriteRgba32(
                    importedLevel.TilesetWidth,
                    importedLevel.TilesetHeight,
                    importedLevel.TilesetRgba.Span);
                tilesetStream.Write(pngData);
            });
    }

    /// <summary>
    /// Writes the common CCE manifest, level document, and tileset entries.
    /// </summary>
    /// <param name="destination">The writable destination stream.</param>
    /// <param name="level">The level data to serialize.</param>
    /// <param name="tilesetWidth">The tileset width in pixels.</param>
    /// <param name="tilesetHeight">The tileset height in pixels.</param>
    /// <param name="writeTileset">The operation that writes the PNG tileset entry.</param>
    private static void WriteArchive(
        Stream destination,
        GameLevel level,
        int tilesetWidth,
        int tilesetHeight,
        Action<Stream> writeTileset)
    {
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));
        }

        int tilesetTileCount = ValidateTileset(tilesetWidth, tilesetHeight);
        LevelDocument levelDocument = GameLevelArchiveData.CreateLevelDocument(level, tilesetTileCount);
        var manifest = new ManifestDocument
        {
            Format = GameLevelFileFormat.FormatIdentifier,
            Version = GameLevelFileFormat.CurrentVersion,
            Level = GameLevelFileFormat.LevelEntryName,
            Tileset = GameLevelFileFormat.TilesetEntryName,
            TileWidth = MapTile.WidthInPixels,
            TileHeight = MapTile.HeightInPixels,
            TilesetWidth = tilesetWidth,
            TilesetHeight = tilesetHeight,
        };

        using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        WriteJsonEntry(archive, GameLevelFileFormat.ManifestEntryName, manifest);
        WriteJsonEntry(archive, GameLevelFileFormat.LevelEntryName, levelDocument);

        ZipArchiveEntry tilesetEntry = archive.CreateEntry(
            GameLevelFileFormat.TilesetEntryName,
            CompressionLevel.NoCompression);
        using Stream tilesetStream = tilesetEntry.Open();
        writeTileset(tilesetStream);
    }

    /// <summary>
    /// Validates that a tileset is a non-empty grid of supported map tiles.
    /// </summary>
    /// <param name="width">The tileset width in pixels.</param>
    /// <param name="height">The tileset height in pixels.</param>
    /// <returns>The total number of tiles contained in the tileset.</returns>
    private static int ValidateTileset(int width, int height)
    {
        if (width <= 0 ||
            height <= 0 ||
            width % MapTile.WidthInPixels != 0 ||
            height % MapTile.HeightInPixels != 0)
        {
            throw new InvalidDataException(
                $"The tileset size must be a positive multiple of " +
                $"{MapTile.WidthInPixels}x{MapTile.HeightInPixels} pixels.");
        }

        try
        {
            return checked(
                width / MapTile.WidthInPixels *
                (height / MapTile.HeightInPixels));
        }
        catch (OverflowException exception)
        {
            throw new InvalidDataException("The tileset dimensions are too large.", exception);
        }
    }

    /// <summary>
    /// Serializes one JSON document into a compressed ZIP entry.
    /// </summary>
    /// <typeparam name="T">The type of document to serialize.</typeparam>
    /// <param name="archive">The destination ZIP archive.</param>
    /// <param name="entryName">The name assigned to the new archive entry.</param>
    /// <param name="document">The document to serialize.</param>
    private static void WriteJsonEntry<T>(ZipArchive archive, string entryName, T document)
    {
        ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        JsonSerializer.Serialize(stream, document, GameLevelArchiveData.JsonOptions);
    }
}
