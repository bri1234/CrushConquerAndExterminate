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

namespace GameAssetConversionLib;

/// <summary>
/// Contains the validated paths of one original KKND2 installation.
/// </summary>
public sealed class Kknd2Installation
{
    private const string LevelsDirectoryName = "LEVELS";
    private const string MultiplayerDirectoryName = "Multi";

    /// <summary>Gets the normalized installation directory.</summary>
    public string BaseDirectory
    {
        get;
    }

    /// <summary>Gets the original multiplayer level paths in stable file-name order.</summary>
    public IReadOnlyList<string> MultiplayerLevelPaths
    {
        get;
    }

    /// <summary>Gets the original singleplayer level paths in stable file-name order.</summary>
    public IReadOnlyList<string> SingleplayerLevelPaths
    {
        get;
    }

    /// <summary>
    /// Creates an immutable validated installation description.
    /// </summary>
    /// <param name="baseDirectory">The normalized installation root.</param>
    /// <param name="multiplayerLevelPaths">The original multiplayer level paths.</param>
    /// <param name="singleplayerLevelPaths">The original singleplayer level paths.</param>
    private Kknd2Installation(
        string baseDirectory,
        IReadOnlyList<string> multiplayerLevelPaths,
        IReadOnlyList<string> singleplayerLevelPaths)
    {
        BaseDirectory = baseDirectory;
        MultiplayerLevelPaths = multiplayerLevelPaths;
        SingleplayerLevelPaths = singleplayerLevelPaths;
    }

    /// <summary>
    /// Finds and validates the map directories and level files used at runtime.
    /// </summary>
    /// <param name="baseDirectory">The KKND2 installation directory.</param>
    /// <returns>The resolved installation paths.</returns>
    public static Kknd2Installation Resolve(string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        string normalizedBaseDirectory = Path.GetFullPath(baseDirectory.Trim());
        if (!Directory.Exists(normalizedBaseDirectory))
        {
            throw new DirectoryNotFoundException(
                $"The KKND2 installation directory does not exist: {normalizedBaseDirectory}");
        }

        string levelsDirectory = FindRequiredChildDirectory(
            normalizedBaseDirectory,
            LevelsDirectoryName);
        string multiplayerDirectory = FindRequiredChildDirectory(
            levelsDirectory,
            MultiplayerDirectoryName);
        string[] multiplayerLevels = Directory
            .EnumerateFiles(multiplayerDirectory, "*", SearchOption.TopDirectoryOnly)
            .Where(path => string.Equals(
                Path.GetExtension(path),
                ".lpm",
                StringComparison.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(path => path, StringComparer.Ordinal)
            .Select(Path.GetFullPath)
            .ToArray();
        if (multiplayerLevels.Length == 0)
        {
            throw new FileNotFoundException(
                $"No KKND2 multiplayer levels were found in '{multiplayerDirectory}'.");
        }

        string[] singleplayerLevels = Directory
            .EnumerateFiles(levelsDirectory, "*", SearchOption.TopDirectoryOnly)
            .Where(path => string.Equals(
                Path.GetExtension(path),
                ".lps",
                StringComparison.OrdinalIgnoreCase))
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(path => path, StringComparer.Ordinal)
            .Select(Path.GetFullPath)
            .ToArray();

        return new Kknd2Installation(
            normalizedBaseDirectory,
            Array.AsReadOnly(multiplayerLevels),
            Array.AsReadOnly(singleplayerLevels));
    }

    /// <summary>
    /// Finds one direct child directory without depending on path casing.
    /// </summary>
    /// <param name="parentDirectory">The directory whose children are searched.</param>
    /// <param name="childName">The required child name.</param>
    /// <returns>The unique matching child path.</returns>
    private static string FindRequiredChildDirectory(string parentDirectory, string childName)
    {
        string[] matches = Directory
            .EnumerateDirectories(parentDirectory, "*", SearchOption.TopDirectoryOnly)
            .Where(path => string.Equals(
                Path.GetFileName(path),
                childName,
                StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToArray();

        return matches.Length switch
        {
            0 => throw new DirectoryNotFoundException(
                $"Required directory '{childName}' was not found below '{parentDirectory}'."),
            1 => Path.GetFullPath(matches[0]),
            _ => throw new InvalidDataException(
                $"Multiple directories named '{childName}' were found below '{parentDirectory}'."),
        };
    }
}
