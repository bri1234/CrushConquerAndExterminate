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

namespace MapEditorApp;

/// <summary>
/// Maintains and persists the map editor's most recently used file paths.
/// </summary>
internal sealed class RecentFileStore
{
    private const int MaximumFiles = 10;
    private readonly List<string> _paths;

    /// <summary>Gets the stored paths in most-recently-used order.</summary>
    internal IReadOnlyList<string> Paths => _paths;

    /// <summary>
    /// Loads the persisted recent-file list.
    /// </summary>
    internal RecentFileStore()
    {
        _paths = Load();
    }

    /// <summary>
    /// Moves a file to the front of the list and persists the result.
    /// </summary>
    /// <param name="filePath">The file path to add.</param>
    internal void Add(string filePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        _paths.RemoveAll(path => string.Equals(path, fullPath, PathComparison));
        _paths.Insert(0, fullPath);
        if (_paths.Count > MaximumFiles)
        {
            _paths.RemoveRange(MaximumFiles, _paths.Count - MaximumFiles);
        }

        Save();
    }

    /// <summary>
    /// Clears and persists the recent-file list.
    /// </summary>
    internal void Clear()
    {
        _paths.Clear();
        Save();
    }

    /// <summary>
    /// Loads unique persisted paths and ignores optional-state failures.
    /// </summary>
    private static List<string> Load()
    {
        try
        {
            if (!File.Exists(StorePath))
            {
                return [];
            }

            var paths = new List<string>();
            foreach (string filePath in File.ReadLines(StorePath))
            {
                if (string.IsNullOrWhiteSpace(filePath))
                {
                    continue;
                }

                string fullPath = Path.GetFullPath(filePath);
                if (!paths.Any(path => string.Equals(path, fullPath, PathComparison)))
                {
                    paths.Add(fullPath);
                }

                if (paths.Count == MaximumFiles)
                {
                    break;
                }
            }

            return paths;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    /// <summary>
    /// Persists the current paths and ignores optional-state failures.
    /// </summary>
    private void Save()
    {
        try
        {
            string? directory = Path.GetDirectoryName(StorePath);
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllLines(StorePath, _paths);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Recent files are optional and must not block the editor.
        }
    }

    /// <summary>Gets the persisted recent-file path.</summary>
    private static string StorePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CrushConquerAndExterminate",
        "MapEditor",
        "recent-files.txt");

    /// <summary>Gets the platform-appropriate absolute-path comparison.</summary>
    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;
}
