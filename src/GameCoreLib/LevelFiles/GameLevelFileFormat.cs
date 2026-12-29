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

namespace GameCoreLib.LevelFiles;

/// <summary>
/// Defines the public identity of the portable CCE game-level file format.
/// </summary>
public static class GameLevelFileFormat
{
    /// <summary>
    /// The file extension used by CCE game-level archives.
    /// </summary>
    public const string FileExtension = ".cce";

    /// <summary>
    /// Identifies CCE game-level manifests independently of the file extension.
    /// </summary>
    internal const string FormatIdentifier = "CrushConquerAndExterminate.GameLevel";

    /// <summary>
    /// The CCE archive format version written and understood by this implementation.
    /// </summary>
    internal const int CurrentVersion = 1;

    /// <summary>
    /// The fixed ZIP entry name of the archive manifest.
    /// </summary>
    internal const string ManifestEntryName = "manifest.json";

    /// <summary>
    /// The fixed ZIP entry name of the serialized level data.
    /// </summary>
    internal const string LevelEntryName = "level.json";

    /// <summary>
    /// The fixed ZIP entry name of the PNG tileset.
    /// </summary>
    internal const string TilesetEntryName = "tileset.png";

    /// <summary>
    /// Validates a CCE file path and converts it to an absolute path.
    /// </summary>
    /// <param name="filePath">The path that must use the <see cref="FileExtension"/> extension.</param>
    /// <returns>The absolute form of <paramref name="filePath"/>.</returns>
    internal static string ValidateFilePath(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!string.Equals(
                Path.GetExtension(filePath),
                FileExtension,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"A game-level file must use the '{FileExtension}' extension.",
                nameof(filePath));
        }

        return Path.GetFullPath(filePath);
    }
}
