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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Saves imported sprite data as a native ZIP-based CCS archive.
/// </summary>
public static class GameSpriteArchiveSaver
{
    private const int PaletteColorCount = 256;
    /// <summary>
    /// Saves archive data to a CCS file, replacing an existing file only after writing succeeds.
    /// </summary>
    /// <param name="filePath">The destination path with a <c>.ccs</c> extension.</param>
    /// <param name="data">The imported archive data to save.</param>
    public static void Save(string filePath, GameSpriteArchiveData data)
    {
        string fullPath = GameSpriteArchiveFileFormat.ValidateFilePath(filePath);
        ArgumentNullException.ThrowIfNull(data);

        string directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("The destination path has no parent directory.", nameof(filePath));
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
                Save(stream, data);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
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
    /// Writes archive data to a stream while leaving the destination open.
    /// </summary>
    /// <param name="destination">The writable destination stream.</param>
    /// <param name="data">The imported archive data to save.</param>
    public static void Save(Stream destination, GameSpriteArchiveData data)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(data);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));
        }

        ValidateArchiveData(data);
        (SpriteDocument[] sprites,
            PaletteDocument[] palettes,
            SpriteLinkDocument[] spriteLinks,
            DirectionalAnimationSetDocument[] directionalAnimationSets,
            PrototypeAnimationSetDocument[] prototypeAnimationSets) =
            GameSpriteArchiveJson.CreateDocuments(data);
        var manifest = new SpriteArchiveManifestDocument
        {
            Format = GameSpriteArchiveFileFormat.FormatIdentifier,
            Version = GameSpriteArchiveFileFormat.CurrentVersion,
        };

        using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        WriteJsonEntry(archive, GameSpriteArchiveFileFormat.ManifestEntryName, manifest);
        WriteJsonEntry(archive, GameSpriteArchiveFileFormat.SpritesEntryName, sprites);
        WriteJsonEntry(archive, GameSpriteArchiveFileFormat.PalettesEntryName, palettes);
        WriteJsonEntry(archive, GameSpriteArchiveFileFormat.SpriteLinksEntryName, spriteLinks);
        WriteJsonEntry(
            archive,
            GameSpriteArchiveFileFormat.DirectionalAnimationsEntryName,
            directionalAnimationSets);
        WriteJsonEntry(
            archive,
            GameSpriteArchiveFileFormat.PrototypeAnimationsEntryName,
            prototypeAnimationSets);

        foreach (GameSpriteData sprite in data.Sprites.OrderBy(sprite => sprite.Id))
        {
            ZipArchiveEntry entry = archive.CreateEntry(
                GameSpriteArchiveFileFormat.GetSpriteImageEntryName(sprite.Id),
                CompressionLevel.NoCompression);
            using Stream imageStream = entry.Open();
            imageStream.Write(sprite.PngData);
        }
    }

    /// <summary>
    /// Validates all cross-references and image metadata before archive creation starts.
    /// </summary>
    /// <param name="data">The archive data to validate.</param>
    internal static void ValidateArchiveData(GameSpriteArchiveData data)
    {
        ValidateData(data, requirePng: true);
    }

    /// <summary>
    /// Validates runtime sprite data that may use direct indexed frames instead of PNG sheets.
    /// </summary>
    /// <param name="data">The runtime data to validate.</param>
    internal static void ValidateRuntimeData(GameSpriteArchiveData data)
    {
        ValidateData(data, requirePng: false);
    }

    /// <summary>Validates sprite metadata and optionally requires CCS-compatible PNG images.</summary>
    /// <param name="data">The data to validate.</param>
    /// <param name="requirePng">Whether every sprite must contain an encoded PNG sheet.</param>
    private static void ValidateData(GameSpriteArchiveData data, bool requirePng)
    {
        var palettesById = new Dictionary<string, GameSpritePalette>(StringComparer.Ordinal);
        foreach (GameSpritePalette? palette in data.Palettes)
        {
            if (palette is null)
            {
                throw new InvalidDataException("The archive contains a null palette.");
            }

            ValidatePalette(palette, palettesById);
        }

        var spriteIds = new HashSet<int>();
        foreach (GameSpriteData? sprite in data.Sprites)
        {
            if (sprite is null)
            {
                throw new InvalidDataException("The archive contains a null sprite.");
            }

            if (requirePng && !sprite.HasPngData)
            {
                throw new InvalidDataException(
                    "Direct indexed runtime sprites cannot be saved as CCS without PNG conversion.");
            }

            ValidateSprite(sprite, palettesById, spriteIds);
        }

        ValidateSpriteLinks(data.SpriteLinks, spriteIds);
        ValidateDirectionalAnimationSets(data.DirectionalAnimationSets, data.Sprites);
        ValidatePrototypeAnimationSets(data.PrototypeAnimationSets, data.Sprites);
    }

    /// <summary>
    /// Validates module-specific prototype animation banks and sprite references.
    /// </summary>
    /// <param name="sets">The prototype animation sets.</param>
    /// <param name="sprites">The available imported sprites.</param>
    private static void ValidatePrototypeAnimationSets(
        IReadOnlyList<GameSpritePrototypeAnimationSet> sets,
        IReadOnlyList<GameSpriteData> sprites)
    {
        var spritesById = sprites.ToDictionary(sprite => sprite.Id);
        var weaponIndices = new HashSet<int>();
        foreach (GameSpritePrototypeAnimationSet? set in sets)
        {
            if (set is null || !weaponIndices.Add(set.WeaponIndex))
            {
                throw new InvalidDataException(
                    "Prototype-animation weapon indices must be unique.");
            }

            ValidateDirectionalAnimationLayer(
                set.WeaponIndex,
                "prototype",
                set.Layer,
                spritesById);
            if (!set.Layer.TryGetBank(GameSpriteDirectionalAnimationState.Normal, out _) ||
                set.Layer.Banks.Any(bank => bank.State is not
                    (GameSpriteDirectionalAnimationState.Normal or
                     GameSpriteDirectionalAnimationState.Fire)))
            {
                throw new InvalidDataException(
                    $"Prototype-animation weapon {set.WeaponIndex} has invalid states.");
            }
        }
    }

    /// <summary>
    /// Validates definition-specific directional banks and every referenced animation.
    /// </summary>
    /// <param name="sets">The directional animation sets.</param>
    /// <param name="sprites">The available imported sprites.</param>
    private static void ValidateDirectionalAnimationSets(
        IReadOnlyList<GameSpriteDirectionalAnimationSet> sets,
        IReadOnlyList<GameSpriteData> sprites)
    {
        var spritesById = sprites.ToDictionary(sprite => sprite.Id);
        var definitionIds = new HashSet<int>();
        foreach (GameSpriteDirectionalAnimationSet? set in sets)
        {
            if (set is null || !definitionIds.Add(set.DefinitionId))
            {
                throw new InvalidDataException(
                    "Directional-animation definition identifiers must be unique.");
            }

            ValidateDirectionalAnimationLayer(set.DefinitionId, "primary", set.Primary, spritesById);
            if (set.Secondary is not null)
            {
                ValidateDirectionalAnimationLayer(set.DefinitionId, "secondary", set.Secondary, spritesById);
            }
        }
    }

    /// <summary>
    /// Validates one directional layer against the referenced sprite animations.
    /// </summary>
    /// <param name="definitionId">The owning object-definition identifier.</param>
    /// <param name="role">The layer role used in diagnostics.</param>
    /// <param name="layer">The directional layer.</param>
    /// <param name="spritesById">The available sprites keyed by identifier.</param>
    private static void ValidateDirectionalAnimationLayer(
        int definitionId,
        string role,
        GameSpriteDirectionalAnimationLayer layer,
        IReadOnlyDictionary<int, GameSpriteData> spritesById)
    {
        if (!spritesById.TryGetValue(layer.SpriteId, out GameSpriteData? sprite))
        {
            throw new InvalidDataException(
                $"Directional-animation definition {definitionId} references missing {role} sprite {layer.SpriteId}.");
        }

        HashSet<int> animationIndices = sprite.Animations.Select(animation => animation.Index).ToHashSet();
        foreach (GameSpriteDirectionalAnimationBank bank in layer.Banks)
        {
            if (!Enum.IsDefined(bank.State) ||
                bank.AnimationIndicesByDirection.Any(index => index is int value && !animationIndices.Contains(value)))
            {
                throw new InvalidDataException(
                    $"Directional-animation definition {definitionId} has an invalid {role} {bank.State} bank.");
            }
        }
    }

    /// <summary>
    /// Validates sprite-link identifiers and their references to imported sprites.
    /// </summary>
    /// <param name="spriteLinks">The sprite relationships to validate.</param>
    /// <param name="spriteIds">The available sprite identifiers.</param>
    private static void ValidateSpriteLinks(
        IReadOnlyList<GameSpriteLink> spriteLinks,
        IReadOnlySet<int> spriteIds)
    {
        var definitionIds = new HashSet<int>();
        var primarySpriteIds = new HashSet<int>();
        foreach (GameSpriteLink? link in spriteLinks)
        {
            if (link is null)
            {
                throw new InvalidDataException("The archive contains a null sprite relationship.");
            }

            if (link.DefinitionId < 0 || !definitionIds.Add(link.DefinitionId))
            {
                throw new InvalidDataException(
                    "Sprite-relationship definition identifiers must be non-negative and unique.");
            }

            if (!primarySpriteIds.Add(link.PrimarySpriteId))
            {
                throw new InvalidDataException(
                    "Each primary sprite can have at most one attached secondary sprite.");
            }

            if (!spriteIds.Contains(link.PrimarySpriteId))
            {
                throw new InvalidDataException(
                    $"Sprite relationship {link.DefinitionId} references missing primary sprite " +
                    $"{link.PrimarySpriteId}.");
            }

            if (!spriteIds.Contains(link.SecondarySpriteId))
            {
                throw new InvalidDataException(
                    $"Sprite relationship {link.DefinitionId} references missing secondary sprite " +
                    $"{link.SecondarySpriteId}.");
            }
        }
    }

    /// <summary>
    /// Validates one imported palette and its unique identifier.
    /// </summary>
    /// <param name="palette">The palette to validate.</param>
    /// <param name="palettesById">The palettes encountered so far, keyed by identifier.</param>
    private static void ValidatePalette(
        GameSpritePalette palette,
        IDictionary<string, GameSpritePalette> palettesById)
    {
        if (string.IsNullOrWhiteSpace(palette.Id) || !palettesById.TryAdd(palette.Id, palette))
        {
            throw new InvalidDataException("Palette identifiers must be non-empty and unique.");
        }

        if (string.IsNullOrWhiteSpace(palette.PaletteSet))
        {
            throw new InvalidDataException($"Palette '{palette.Id}' has no palette-set identifier.");
        }

        if (!Enum.IsDefined(palette.Faction))
        {
            throw new InvalidDataException($"Palette '{palette.Id}' has an invalid faction.");
        }

        if (palette.PlayerColor is int playerColor && (uint)playerColor >= GameRules.PlayerColorCount)
        {
            throw new InvalidDataException($"Palette '{palette.Id}' has an invalid player color.");
        }

        if (palette.ColorsArgb.Count != PaletteColorCount)
        {
            throw new InvalidDataException(
                $"Palette '{palette.Id}' must contain exactly {PaletteColorCount} colors.");
        }
    }

    /// <summary>
    /// Validates one imported sprite and all of its nested metadata.
    /// </summary>
    /// <param name="sprite">The sprite to validate.</param>
    /// <param name="palettesById">The palettes available to frames, keyed by identifier.</param>
    /// <param name="spriteIds">The set of sprite identifiers encountered so far.</param>
    private static void ValidateSprite(
        GameSpriteData sprite,
        IReadOnlyDictionary<string, GameSpritePalette> palettesById,
        ISet<int> spriteIds)
    {
        if (sprite.Id < 0 || !spriteIds.Add(sprite.Id))
        {
            throw new InvalidDataException("Sprite identifiers must be non-negative and unique.");
        }

        if (!Enum.IsDefined(sprite.Category) || !Enum.IsDefined(sprite.Faction))
        {
            throw new InvalidDataException($"Sprite {sprite.Id} contains an invalid enum value.");
        }

        if (sprite.HasPngData)
        {
            var png = PngWriter.ReadInfo(sprite.PngData);
            if (png.Width != sprite.ImageWidth || png.Height != sprite.ImageHeight || png.BitDepth != 8)
            {
                throw new InvalidDataException($"Sprite {sprite.Id} PNG metadata does not match its image.");
            }

            if (png.ColorType != 0)
            {
                throw new InvalidDataException($"Sprite {sprite.Id} PNG must contain palette indices.");
            }
        }

        if (sprite.Animations.Count == 0)
        {
            throw new InvalidDataException($"Sprite {sprite.Id} must contain at least one animation.");
        }

        var animationIndices = new HashSet<int>();
        foreach (GameSpriteAnimation animation in sprite.Animations)
        {
            ValidateAnimation(sprite, animation, palettesById, animationIndices);
        }

        var directionTableIndices = new HashSet<int>();
        foreach (GameSpriteDirectionTable table in sprite.DirectionTables)
        {
            if (table.Index < 0 || !directionTableIndices.Add(table.Index) ||
                table.AnimationIndicesByDirection.Count == 0 ||
                table.AnimationIndicesByDirection.Any(index => !animationIndices.Contains(index)))
            {
                throw new InvalidDataException($"Sprite {sprite.Id} contains an invalid direction table.");
            }
        }
    }

    /// <summary>
    /// Validates one animation, its frames, and palette references.
    /// </summary>
    /// <param name="sprite">The owning sprite.</param>
    /// <param name="animation">The animation to validate.</param>
    /// <param name="palettesById">The available palettes keyed by identifier.</param>
    /// <param name="animationIndices">The set of animation indices encountered so far.</param>
    private static void ValidateAnimation(
        GameSpriteData sprite,
        GameSpriteAnimation animation,
        IReadOnlyDictionary<string, GameSpritePalette> palettesById,
        ISet<int> animationIndices)
    {
        if (animation.Index < 0 || !animationIndices.Add(animation.Index) ||
            animation.Terminator is not (0 or -1) ||
            animation.Frames.Count == 0)
        {
            throw new InvalidDataException($"Sprite {sprite.Id} contains an invalid animation.");
        }

        var frameIndices = new HashSet<int>();
        foreach (GameSpriteFrame frame in animation.Frames)
        {
            if (frame.Index < 0 || !frameIndices.Add(frame.Index))
            {
                throw new InvalidDataException($"Sprite {sprite.Id} contains duplicate or invalid frame indices.");
            }

            Rectangle rectangle = frame.SourceRectangle;
            bool invalidRectangle = rectangle.X < 0 || rectangle.Y < 0 ||
                rectangle.Width <= 0 || rectangle.Height <= 0;
            if (sprite.HasPngData)
            {
                invalidRectangle |=
                    (long)rectangle.Right > sprite.ImageWidth ||
                    (long)rectangle.Bottom > sprite.ImageHeight;
            }
            else
            {
                invalidRectangle |= rectangle.X != 0 || rectangle.Y != 0 ||
                    !sprite.TryGetIndexedPixels(frame, out _);
            }

            if (invalidRectangle)
            {
                throw new InvalidDataException($"Sprite {sprite.Id} contains an invalid frame pixel source.");
            }

            if (frame.PaletteSelections.Count == 0 ||
                frame.PaletteSelections[0].Role != GameSpritePaletteRole.Primary)
            {
                throw new InvalidDataException($"Sprite {sprite.Id} has no primary frame palette.");
            }

            var roles = new HashSet<GameSpritePaletteRole>();
            foreach (GameSpritePaletteSelection selection in frame.PaletteSelections)
            {
                if (!Enum.IsDefined(selection.Role) || !roles.Add(selection.Role) ||
                    !Enum.IsDefined(selection.Binding))
                {
                    throw new InvalidDataException($"Sprite {sprite.Id} contains an invalid palette selection.");
                }

                int expectedPaletteCount = selection.Binding == GameSpritePaletteBinding.LpkDefault
                    ? 1
                    : GameRules.PlayerColorCount;
                if (sprite.Faction == GameSpriteFaction.None &&
                    selection.Binding is (GameSpritePaletteBinding.SpriteT or GameSpritePaletteBinding.SpriteB))
                {
                    expectedPaletteCount *= 3;
                }
                if (selection.PaletteIds.Count != expectedPaletteCount)
                {
                    throw new InvalidDataException($"Sprite {sprite.Id} contains an invalid number of frame palettes.");
                }

                ValidateFramePalettes(sprite, selection, palettesById);
            }
        }
    }

    /// <summary>
    /// Validates that a frame's palette references match its declared binding.
    /// </summary>
    private static void ValidateFramePalettes(
        GameSpriteData sprite,
        GameSpritePaletteSelection selection,
        IReadOnlyDictionary<string, GameSpritePalette> palettesById)
    {
        string expectedSet = selection.Binding switch
        {
            GameSpritePaletteBinding.SpriteT => "spritet",
            GameSpritePaletteBinding.SpriteB => "spriteb",
            _ => "local/",
        };

        for (int index = 0; index < selection.PaletteIds.Count; index++)
        {
            string paletteId = selection.PaletteIds[index];
            if (string.IsNullOrWhiteSpace(paletteId) ||
                !palettesById.TryGetValue(paletteId, out GameSpritePalette? palette))
            {
                throw new InvalidDataException($"Sprite {sprite.Id} references a missing frame palette.");
            }

            bool matchesSet = selection.Binding is GameSpritePaletteBinding.SpriteT or GameSpritePaletteBinding.SpriteB
                ? string.Equals(palette.PaletteSet, expectedSet, StringComparison.Ordinal)
                : palette.PaletteSet.StartsWith(expectedSet, StringComparison.Ordinal);
            int? expectedPlayerColor = selection.Binding == GameSpritePaletteBinding.LpkDefault
                ? null
                : index % GameRules.PlayerColorCount;
            GameSpriteFaction expectedFaction = selection.PaletteIds.Count ==
                3 * GameRules.PlayerColorCount
                    ? (GameSpriteFaction)((int)GameSpriteFaction.Remnants +
                        index / GameRules.PlayerColorCount)
                    : sprite.Faction;
            if (!matchesSet ||
                palette.Faction != expectedFaction ||
                palette.PlayerColor != expectedPlayerColor)
            {
                throw new InvalidDataException(
                    $"Sprite {sprite.Id} contains a palette that does not match its frame binding.");
            }
        }

    }

    /// <summary>
    /// Serializes one JSON document into a compressed ZIP entry.
    /// </summary>
    /// <typeparam name="T">The document type.</typeparam>
    /// <param name="archive">The destination ZIP archive.</param>
    /// <param name="entryName">The exact ZIP entry name.</param>
    /// <param name="document">The document to serialize.</param>
    private static void WriteJsonEntry<T>(ZipArchive archive, string entryName, T document)
    {
        ZipArchiveEntry entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        JsonSerializer.Serialize(stream, document, GameSpriteArchiveJson.Options);
    }
}
