/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using GameCoreLib.LevelFiles;

namespace GameApp.Multiplayer;

/// <summary>
/// Calculates compatibility fingerprints from serialized CCE level data.
/// </summary>
internal static class MultiplayerMapFingerprint
{
    /// <summary>
    /// Hashes all logical CCE entries while ignoring ZIP compression and entry metadata.
    /// </summary>
    /// <param name="archiveStream">A readable, seekable CCE archive stream.</param>
    /// <returns>The first 64 bits of the SHA-256 level-document hash.</returns>
    internal static ulong Compute(Stream archiveStream)
    {
        ArgumentNullException.ThrowIfNull(archiveStream);
        if (!archiveStream.CanRead || !archiveStream.CanSeek)
        {
            throw new ArgumentException(
                "The map archive stream must be readable and seekable.",
                nameof(archiveStream));
        }

        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendEntry(hash, archive, GameLevelFileFormat.ManifestEntryName);
        AppendEntry(hash, archive, GameLevelFileFormat.LevelEntryName);
        AppendEntry(hash, archive, GameLevelFileFormat.TilesetEntryName);
        byte[] result = hash.GetHashAndReset();
        return BinaryPrimitives.ReadUInt64LittleEndian(result);
    }

    /// <summary>
    /// Appends one named archive entry with an unambiguous length boundary.
    /// </summary>
    private static void AppendEntry(
        IncrementalHash hash,
        ZipArchive archive,
        string entryName)
    {
        ZipArchiveEntry entry = archive.GetEntry(entryName)
            ?? throw new InvalidDataException(
                $"The map archive does not contain '{entryName}'.");
        byte[] name = Encoding.UTF8.GetBytes(entryName);
        hash.AppendData(name);
        Span<byte> length = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(length, entry.Length);
        hash.AppendData(length);
        using Stream entryStream = entry.Open();
        var buffer = new byte[81920];
        int bytesRead;
        while ((bytesRead = entryStream.Read(buffer)) > 0)
        {
            hash.AppendData(buffer, 0, bytesRead);
        }
    }
}
