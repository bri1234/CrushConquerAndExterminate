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

using GameApp.Storage;
using GameCoreLib.Helper;

namespace GameApp.Saves;

/// <summary>
/// Stores, rotates, lists, and reads save games in the current user's save directory.
/// </summary>
/// <remarks>
/// Automatic saves use a fixed set of slot file names and overwrite the oldest of them. Fixed
/// names keep the number of files bounded no matter how a write is interrupted, which a naming
/// scheme based on timestamps cannot promise: there, every failed cleanup leaves a file behind.
///
/// Saves the player made have their own names and take no part in the rotation. An automatic
/// save must never consume the one the player deliberately kept.
/// </remarks>
internal sealed class GameSaveStore
{
    /// <summary>The number of rotating automatic save slots.</summary>
    internal const int AutosaveSlotCount = 10;

    private const string AutosaveFilePrefix = "autosave-";
    private const string ManualFilePrefix = "save-";

    private readonly string _directoryPath;

    /// <summary>
    /// Creates a save store for one explicit directory.
    /// </summary>
    /// <param name="directoryPath">The directory holding the save files.</param>
    internal GameSaveStore(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        _directoryPath = Path.GetFullPath(directoryPath);
    }

    /// <summary>
    /// Creates the default store in the current user's save directory.
    /// </summary>
    /// <returns>The platform-specific save store.</returns>
    internal static GameSaveStore CreateDefault() =>
        new(GameAssetLocator.GetWritableSaveDirectory());

    /// <summary>Gets the directory the save files live in.</summary>
    internal string DirectoryPath => _directoryPath;

    /// <summary>
    /// Writes one save game, rotating the automatic slots when needed.
    /// </summary>
    /// <param name="document">The save to write.</param>
    /// <returns>The path the save was written to.</returns>
    internal string Write(GameSaveDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Directory.CreateDirectory(_directoryPath);
        string path = document.Header.Kind == GameSaveKind.Autosave
            ? GetRotatingAutosavePath()
            : GetManualSavePath(document.Header.SavedAtUtc);
        byte[] content = GameSaveCodec.Serialize(document);
        AtomicFile.Write(path, stream => stream.Write(content));
        return path;
    }

    /// <summary>
    /// Reads the descriptions of every readable save, newest first.
    /// </summary>
    /// <returns>The listed saves with their file paths.</returns>
    /// <remarks>
    /// A file that cannot be read is skipped rather than reported. A single damaged save must
    /// not stop the player from seeing and loading the others.
    /// </remarks>
    internal IReadOnlyList<GameSaveEntry> List()
    {
        if (!Directory.Exists(_directoryPath))
        {
            return [];
        }

        var entries = new List<GameSaveEntry>();
        foreach (string path in Directory.EnumerateFiles(
            _directoryPath,
            "*" + GameSaveCodec.FileExtension))
        {
            if (TryReadHeader(path) is GameSaveHeader header)
            {
                entries.Add(new GameSaveEntry(path, header));
            }
        }

        return entries
            .OrderByDescending(entry => entry.Header.SavedAtUtc)
            .ThenBy(entry => entry.Path, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Reads one complete save game.
    /// </summary>
    /// <param name="path">The save file path.</param>
    /// <returns>The decoded save.</returns>
    internal static GameSaveDocument Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return GameSaveCodec.Deserialize(File.ReadAllBytes(path));
    }

    /// <summary>
    /// Chooses the automatic slot to overwrite.
    /// </summary>
    /// <returns>The path of the free or oldest automatic slot.</returns>
    /// <remarks>
    /// A slot that does not exist, or whose header cannot be read, is taken first: an empty
    /// rotation fills up before it starts overwriting, and a damaged file is the one the player
    /// loses least by replacing.
    /// </remarks>
    private string GetRotatingAutosavePath()
    {
        string? oldestPath = null;
        DateTimeOffset oldestTimestamp = DateTimeOffset.MaxValue;
        for (int slot = 1; slot <= AutosaveSlotCount; slot++)
        {
            string path = Path.Combine(
                _directoryPath,
                $"{AutosaveFilePrefix}{slot:D2}{GameSaveCodec.FileExtension}");
            if (!File.Exists(path) || TryReadHeader(path) is not GameSaveHeader header)
            {
                return path;
            }

            if (header.SavedAtUtc < oldestTimestamp)
            {
                oldestTimestamp = header.SavedAtUtc;
                oldestPath = path;
            }
        }

        return oldestPath!;
    }

    /// <summary>
    /// Builds the file path of a save the player made.
    /// </summary>
    /// <param name="savedAtUtc">The time the save was written.</param>
    /// <returns>The unique manual save path.</returns>
    private string GetManualSavePath(DateTimeOffset savedAtUtc)
    {
        string stamp = savedAtUtc.UtcDateTime.ToString(
            "yyyyMMdd-HHmmss",
            System.Globalization.CultureInfo.InvariantCulture);
        string path = Path.Combine(
            _directoryPath,
            $"{ManualFilePrefix}{stamp}{GameSaveCodec.FileExtension}");
        int suffix = 1;
        while (File.Exists(path))
        {
            path = Path.Combine(
                _directoryPath,
                $"{ManualFilePrefix}{stamp}-{suffix++}{GameSaveCodec.FileExtension}");
        }

        return path;
    }

    /// <summary>
    /// Reads one description, returning nothing when the file cannot be understood.
    /// </summary>
    /// <param name="path">The save file path.</param>
    /// <returns>The description, or <see langword="null"/> when it is unreadable.</returns>
    private static GameSaveHeader? TryReadHeader(string path)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                FileOptions.SequentialScan);
            return GameSaveCodec.ReadHeader(stream);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }
}
