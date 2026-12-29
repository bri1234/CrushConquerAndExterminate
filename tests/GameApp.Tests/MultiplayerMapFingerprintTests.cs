/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using System.IO.Compression;
using System.Text;
using GameApp.Multiplayer;
using GameCoreLib.LevelFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies stable fingerprints of serialized multiplayer level content.
/// </summary>
public sealed class MultiplayerMapFingerprintTests
{
    /// <summary>
    /// Ignores ZIP entry metadata while detecting changed level content.
    /// </summary>
    [Fact]
    public void FingerprintUsesLevelDocumentContent()
    {
        using MemoryStream first = CreateArchive("{\"widthInTiles\":80}", [1, 2, 3], new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using MemoryStream sameLevel = CreateArchive("{\"widthInTiles\":80}", [1, 2, 3], new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using MemoryStream changed = CreateArchive("{\"widthInTiles\":81}", [1, 2, 3], new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using MemoryStream changedTileset = CreateArchive("{\"widthInTiles\":80}", [1, 2, 4], new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

        ulong fingerprint = MultiplayerMapFingerprint.Compute(first);

        Assert.Equal(fingerprint, MultiplayerMapFingerprint.Compute(sameLevel));
        Assert.NotEqual(fingerprint, MultiplayerMapFingerprint.Compute(changed));
        Assert.NotEqual(fingerprint, MultiplayerMapFingerprint.Compute(changedTileset));
    }

    /// <summary>
    /// Creates a minimal archive containing the level entry required by the fingerprint reader.
    /// </summary>
    private static MemoryStream CreateArchive(
        string levelJson,
        byte[] tileset,
        DateTimeOffset timestamp)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, GameLevelFileFormat.ManifestEntryName, "{}"u8, timestamp);
            WriteEntry(
                archive,
                GameLevelFileFormat.LevelEntryName,
                Encoding.UTF8.GetBytes(levelJson),
                timestamp);
            WriteEntry(archive, GameLevelFileFormat.TilesetEntryName, tileset, timestamp);
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// Writes one timestamped probe entry.
    /// </summary>
    private static void WriteEntry(
        ZipArchive archive,
        string name,
        ReadOnlySpan<byte> data,
        DateTimeOffset timestamp)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name);
        entry.LastWriteTime = timestamp;
        using Stream entryStream = entry.Open();
        entryStream.Write(data);
    }
}
