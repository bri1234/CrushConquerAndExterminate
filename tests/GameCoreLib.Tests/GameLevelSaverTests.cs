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
using GameCoreLib.Helper;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies CPU-side CCE persistence used by the batch level importer.
/// </summary>
public sealed class GameLevelSaverTests
{
    /// <summary>
    /// Verifies that imported RGBA tilesets are written with the existing CCE format version.
    /// </summary>
    [Fact]
    public void ImportedLevelDataWritesCompleteCceArchive()
    {
        var level = new GameLevel(new GameMap(1, 1));
        byte[] rgba = new byte[MapTile.WidthInPixels * MapTile.HeightInPixels * 4];
        rgba[0] = 10;
        rgba[1] = 20;
        rgba[2] = 30;
        rgba[3] = 40;
        var importedLevel = new ImportedGameLevelData(
            level,
            MapTile.WidthInPixels,
            MapTile.HeightInPixels,
            rgba);
        using var destination = new MemoryStream();

        GameLevelSaver.Save(destination, importedLevel);

        destination.Position = 0;
        using var archive = new ZipArchive(destination, ZipArchiveMode.Read, leaveOpen: true);
        ManifestDocument manifest = ReadJsonEntry<ManifestDocument>(archive, "manifest.json");
        LevelDocument levelDocument = ReadJsonEntry<LevelDocument>(archive, "level.json");
        ZipArchiveEntry tilesetEntry = Assert.Single(
            archive.Entries,
            entry => entry.FullName == "tileset.png");
        using Stream tilesetStream = tilesetEntry.Open();
        using var tilesetData = new MemoryStream();
        tilesetStream.CopyTo(tilesetData);
        (int width, int height, byte bitDepth, byte colorType) =
            PngWriter.ReadInfo(tilesetData.ToArray());

        Assert.Equal(GameLevelFileFormat.FormatIdentifier, manifest.Format);
        Assert.Equal(GameLevelFileFormat.CurrentVersion, manifest.Version);
        Assert.Equal(MapTile.WidthInPixels, manifest.TilesetWidth);
        Assert.Equal(MapTile.HeightInPixels, manifest.TilesetHeight);
        Assert.Equal(1, levelDocument.WidthInTiles);
        Assert.Equal(1, levelDocument.HeightInTiles);
        Assert.Equal(MapTile.WidthInPixels, width);
        Assert.Equal(MapTile.HeightInPixels, height);
        Assert.Equal(8, bitDepth);
        Assert.Equal(6, colorType);
    }

    /// <summary>
    /// Reads one JSON document from a CCE archive.
    /// </summary>
    /// <typeparam name="T">The document type to deserialize.</typeparam>
    /// <param name="archive">The source archive.</param>
    /// <param name="entryName">The required entry name.</param>
    /// <returns>The deserialized document.</returns>
    private static T ReadJsonEntry<T>(ZipArchive archive, string entryName)
    {
        ZipArchiveEntry entry = Assert.Single(
            archive.Entries,
            candidate => candidate.FullName == entryName);
        using Stream stream = entry.Open();
        return JsonSerializer.Deserialize<T>(stream, GameLevelArchiveData.JsonOptions)
            ?? throw new InvalidDataException($"Archive entry '{entryName}' is empty.");
    }
}
