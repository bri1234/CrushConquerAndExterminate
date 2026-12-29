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

using GameCoreLib.SpriteFiles;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameAssetConversionLib;

/// <summary>
/// Loads original KKND2 sprite data into the native in-memory sprite model.
/// </summary>
public static class Kknd2SpriteLoader
{
    /// <summary>
    /// Reads sprites, palettes, and compiled runtime relationships without writing an archive.
    /// </summary>
    /// <param name="installation">The resolved original installation.</param>
    /// <returns>The complete in-memory sprite data.</returns>
    public static GameSpriteArchiveData Load(Kknd2Installation installation)
    {
        return Load(installation, NullLogger<GameSpriteImporter>.Instance);
    }

    /// <summary>
    /// Reads original sprites into direct palette-indexed frame buffers without producing PNG data.
    /// </summary>
    /// <param name="installation">The resolved original installation.</param>
    /// <returns>The complete in-memory sprite data.</returns>
    public static GameSpriteArchiveData LoadIndexed(Kknd2Installation installation)
    {
        return LoadIndexed(installation, NullLogger<GameSpriteImporter>.Instance);
    }

    /// <summary>
    /// Reads sprites, palettes, and compiled runtime relationships without writing an archive.
    /// </summary>
    /// <param name="installation">The resolved original installation.</param>
    /// <param name="logger">The logger that records import progress.</param>
    /// <returns>The complete in-memory sprite data.</returns>
    public static GameSpriteArchiveData Load(
        Kknd2Installation installation,
        ILogger<GameSpriteImporter> logger)
    {
        return Load(installation, logger, useIndexedFrames: false);
    }

    /// <summary>
    /// Reads original sprites into direct palette-indexed frame buffers without producing PNG data.
    /// </summary>
    /// <param name="installation">The resolved original installation.</param>
    /// <param name="logger">The logger that records import progress.</param>
    /// <param name="options">Optional import settings for runtime replacements.</param>
    /// <returns>The requested in-memory sprite data.</returns>
    public static GameSpriteArchiveData LoadIndexed(
        Kknd2Installation installation,
        ILogger<GameSpriteImporter> logger,
        GameSpriteImportOptions? options = null)
    {
        return Load(installation, logger, useIndexedFrames: true, options);
    }

    /// <summary>
    /// Reads original sprites through the selected pixel-data path.
    /// </summary>
    /// <param name="installation">The resolved original installation.</param>
    /// <param name="logger">The logger that records import progress.</param>
    /// <param name="useIndexedFrames">Whether to retain raw frame indices instead of PNG sheets.</param>
    /// <param name="options">Optional settings for indexed sprites.</param>
    /// <returns>The requested in-memory sprite data.</returns>
    private static GameSpriteArchiveData Load(
        Kknd2Installation installation,
        ILogger<GameSpriteImporter> logger,
        bool useIndexedFrames,
        GameSpriteImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(installation);
        ArgumentNullException.ThrowIfNull(logger);

        IReadOnlyDictionary<string, string> files = FindRequiredFiles(installation.BaseDirectory);
        string sprites = files["gamesprt.lpk"];
        string spriteBDirectory = Path.GetDirectoryName(files["spriteb.pal"])
            ?? throw new InvalidDataException("The spriteb.pal path has no parent directory.");
        string spriteTDirectory = Path.GetDirectoryName(files["spritet.pal"])
            ?? throw new InvalidDataException("The spritet.pal path has no parent directory.");
        if (!string.Equals(spriteBDirectory, spriteTDirectory, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "The files spriteb.pal and spritet.pal must reside in the same directory.");
        }

        logger.LogInformation(
            "Importing KKND2 sprites from {GameSpritesPath}",
            sprites);

        var importer = new GameSpriteImporter();
        GameSpriteArchiveData imported = useIndexedFrames
            ? importer.ImportIndexed(sprites, spriteBDirectory,
                options ?? new GameSpriteImportOptions())
            : importer.Import(sprites, spriteBDirectory);
        var result = new GameSpriteArchiveData(
            imported.Sprites,
            imported.Palettes,
            GameSpriteLinkData.Create(imported.Sprites),
            GameSpriteDirectionalAnimationData.Create(imported.Sprites),
            GameSpritePrototypeAnimationData.Create(imported.Sprites));
        logger.LogInformation(
            "Imported {SpriteCount} sprites, {PaletteCount} palettes, " +
            "{LinkCount} links, {DirectionalAnimationCount} directional animations, and " +
            "{PrototypeAnimationCount} prototype animations",
            result.Sprites.Count,
            result.Palettes.Count,
            result.SpriteLinks.Count,
            result.DirectionalAnimationSets.Count,
            result.PrototypeAnimationSets.Count);
        return result;
    }

    private static readonly string[] RequiredFileNames =
    [
        "gamesprt.lpk",
        "spriteb.pal",
        "spritet.pal",
    ];

    /// <summary>
    /// Searches for each required original file without following directory reparse points.
    /// </summary>
    /// <param name="baseDirectory">The installation root to search.</param>
    /// <returns>The unique required paths keyed by file name.</returns>
    private static IReadOnlyDictionary<string, string> FindRequiredFiles(string baseDirectory)
    {
        var matchesByName = RequiredFileNames.ToDictionary(
            fileName => fileName,
            _ => new List<string>(),
            StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        foreach (string path in Directory.EnumerateFiles(baseDirectory, "*", options))
        {
            if (matchesByName.TryGetValue(Path.GetFileName(path), out List<string>? matches))
            {
                matches.Add(Path.GetFullPath(path));
            }
        }

        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string fileName in RequiredFileNames)
        {
            List<string> matches = matchesByName[fileName];
            matches.Sort(StringComparer.Ordinal);
            if (matches.Count == 0)
            {
                throw new FileNotFoundException(
                    $"Required KKND2 file '{fileName}' was not found below '{baseDirectory}'.");
            }

            if (matches.Count > 1)
            {
                throw new InvalidDataException(
                    $"Multiple files named '{fileName}' were found below '{baseDirectory}': " +
                    string.Join(", ", matches));
            }

            files.Add(fileName, matches[0]);
        }

        return files;
    }
}
