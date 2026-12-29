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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Loads and validates native CCS sprite archives and creates their GPU resources.
/// </summary>
public static class GameSpriteArchiveLoader
{
    /// <summary>
    /// Creates GPU textures and a runtime archive from validated in-memory sprite data.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create sprite textures.</param>
    /// <param name="data">The in-memory sprite data to load.</param>
    /// <returns>The loaded archive that owns its GPU textures.</returns>
    public static GameSpriteArchive Load(
        GraphicsDevice graphicsDevice,
        GameSpriteArchiveData data)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(data);
        ValidateRuntimeData(data);
        return CreateRuntimeArchive(graphicsDevice, data);
    }

    private const long MaximumManifestSize = 64 * 1024;
    private const long MaximumSpritesDocumentSize = 512L * 1024 * 1024;
    private const long MaximumPalettesDocumentSize = 512L * 1024 * 1024;
    private const long MaximumSpriteLinksDocumentSize = 16L * 1024 * 1024;
    private const long MaximumDirectionalAnimationsDocumentSize = 64L * 1024 * 1024;
    private const long MaximumPrototypeAnimationsDocumentSize = 16L * 1024 * 1024;
    private const long MaximumSpriteImageSize = 512L * 1024 * 1024;

    /// <summary>
    /// Loads a CCS file and creates its sprite textures and palette data.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    /// <param name="filePath">The source path with a <c>.ccs</c> extension.</param>
    /// <returns>The loaded archive, which must be disposed by the caller.</returns>
    public static GameSpriteArchive Load(GraphicsDevice graphicsDevice, string filePath)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        string fullPath = GameSpriteArchiveFileFormat.ValidateFilePath(filePath);

        using var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.SequentialScan);
        return Load(graphicsDevice, stream);
    }

    /// <summary>
    /// Loads a CCS archive from a stream while leaving the source open.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    /// <param name="source">The readable source stream.</param>
    /// <returns>The loaded archive, which must be disposed by the caller.</returns>
    public static GameSpriteArchive Load(GraphicsDevice graphicsDevice, Stream source)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        return CreateRuntimeArchive(graphicsDevice, ReadArchiveData(source));
    }

    /// <summary>
    /// Reads and validates CPU-side archive data without creating GPU resources.
    /// </summary>
    /// <param name="source">The readable CCS source stream.</param>
    /// <returns>The validated CPU-side archive data.</returns>
    internal static GameSpriteArchiveData ReadArchiveData(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("The source stream must be readable.", nameof(source));
        }

        if (source.CanSeek)
        {
            return ReadSeekableStream(source);
        }

        using var buffered = new MemoryStream();
        source.CopyTo(buffered);
        buffered.Position = 0;
        return ReadSeekableStream(buffered);
    }

    /// <summary>
    /// Reads and validates CPU-side data from a seekable CCS stream.
    /// </summary>
    /// <param name="source">The readable and seekable CCS stream.</param>
    /// <returns>The validated CPU-side archive data.</returns>
    private static GameSpriteArchiveData ReadSeekableStream(Stream source)
    {
        using var archive = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        SpriteArchiveManifestDocument manifest = ReadJsonEntry<SpriteArchiveManifestDocument>(
            GetRequiredEntry(archive, GameSpriteArchiveFileFormat.ManifestEntryName, MaximumManifestSize));
        ValidateManifest(manifest);

        SpriteDocument[] spriteDocuments = ReadJsonEntry<SpriteDocument[]>(
            GetRequiredEntry(archive, GameSpriteArchiveFileFormat.SpritesEntryName, MaximumSpritesDocumentSize));
        PaletteDocument[] paletteDocuments = ReadJsonEntry<PaletteDocument[]>(
            GetRequiredEntry(archive, GameSpriteArchiveFileFormat.PalettesEntryName, MaximumPalettesDocumentSize));
        SpriteLinkDocument[] spriteLinkDocuments = ReadJsonEntry<SpriteLinkDocument[]>(
            GetRequiredEntry(
                archive,
                GameSpriteArchiveFileFormat.SpriteLinksEntryName,
                MaximumSpriteLinksDocumentSize));
        DirectionalAnimationSetDocument[] directionalAnimationSetDocuments =
            ReadJsonEntry<DirectionalAnimationSetDocument[]>(
                GetRequiredEntry(
                    archive,
                    GameSpriteArchiveFileFormat.DirectionalAnimationsEntryName,
                    MaximumDirectionalAnimationsDocumentSize));
        PrototypeAnimationSetDocument[] prototypeAnimationSetDocuments =
            ReadJsonEntry<PrototypeAnimationSetDocument[]>(
                GetRequiredEntry(
                    archive,
                    GameSpriteArchiveFileFormat.PrototypeAnimationsEntryName,
                    MaximumPrototypeAnimationsDocumentSize));

        GameSpriteArchiveData data = CreateArchiveData(
            archive,
            spriteDocuments,
            paletteDocuments,
            spriteLinkDocuments,
            directionalAnimationSetDocuments,
            prototypeAnimationSetDocuments);
        ValidateEntrySet(archive, data.Sprites);
        GameSpriteArchiveSaver.ValidateArchiveData(data);
        return data;
    }

    /// <summary>
    /// Converts deserialized JSON documents and PNG entries into validated archive data.
    /// </summary>
    /// <param name="archive">The source ZIP archive.</param>
    /// <param name="spriteDocuments">The sprite metadata documents.</param>
    /// <param name="paletteDocuments">The palette metadata documents.</param>
    /// <param name="spriteLinkDocuments">The primary-to-secondary sprite relationship documents.</param>
    /// <param name="directionalAnimationSetDocuments">The directional animation set documents.</param>
    /// <param name="prototypeAnimationSetDocuments">The prototype upper animation set documents.</param>
    /// <returns>The reconstructed CPU-side archive data.</returns>
    private static GameSpriteArchiveData CreateArchiveData(
        ZipArchive archive,
        IReadOnlyList<SpriteDocument> spriteDocuments,
        IReadOnlyList<PaletteDocument> paletteDocuments,
        IReadOnlyList<SpriteLinkDocument> spriteLinkDocuments,
        IReadOnlyList<DirectionalAnimationSetDocument> directionalAnimationSetDocuments,
        IReadOnlyList<PrototypeAnimationSetDocument> prototypeAnimationSetDocuments)
    {
        var palettes = new List<GameSpritePalette>(paletteDocuments.Count);
        foreach (PaletteDocument? palette in paletteDocuments)
        {
            palettes.Add(CreatePalette(
                palette ?? throw new InvalidDataException("The CCS archive contains a null palette.")));
        }

        var sprites = new List<GameSpriteData>(spriteDocuments.Count);
        foreach (SpriteDocument? sprite in spriteDocuments)
        {
            SpriteDocument validSprite = sprite
                ?? throw new InvalidDataException("The CCS archive contains a null sprite.");
            string expectedImage = GameSpriteArchiveFileFormat.GetSpriteImageEntryName(validSprite.Id);
            if (!string.Equals(validSprite.Image, expectedImage, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"Sprite {validSprite.Id} references an invalid PNG entry name.");
            }

            byte[] pngData = ReadEntryBytes(
                GetRequiredEntry(archive, validSprite.Image, MaximumSpriteImageSize));
            sprites.Add(CreateSpriteData(validSprite, pngData));
        }

        var spriteLinks = new List<GameSpriteLink>(spriteLinkDocuments.Count);
        foreach (SpriteLinkDocument? spriteLink in spriteLinkDocuments)
        {
            SpriteLinkDocument validLink = spriteLink
                ?? throw new InvalidDataException("The CCS archive contains a null sprite relationship.");
            try
            {
                spriteLinks.Add(new GameSpriteLink(
                    validLink.DefinitionId,
                    validLink.PrimarySpriteId,
                    validLink.SecondarySpriteId));
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException(
                    "The CCS archive contains an invalid sprite relationship.",
                    exception);
            }
        }

        var directionalAnimationSets = new List<GameSpriteDirectionalAnimationSet>(
            directionalAnimationSetDocuments.Count);
        foreach (DirectionalAnimationSetDocument? set in directionalAnimationSetDocuments)
        {
            directionalAnimationSets.Add(CreateDirectionalAnimationSet(
                set ?? throw new InvalidDataException(
                    "The CCS archive contains a null directional animation set.")));
        }

        var prototypeAnimationSets = new List<GameSpritePrototypeAnimationSet>(
            prototypeAnimationSetDocuments.Count);
        foreach (PrototypeAnimationSetDocument? set in prototypeAnimationSetDocuments)
        {
            PrototypeAnimationSetDocument validSet = set
                ?? throw new InvalidDataException(
                    "The CCS archive contains a null prototype animation set.");
            if (validSet.Layer is null)
            {
                throw new InvalidDataException(
                    $"Prototype-animation weapon {validSet.WeaponIndex} has no layer.");
            }

            try
            {
                prototypeAnimationSets.Add(new GameSpritePrototypeAnimationSet(
                    validSet.WeaponIndex,
                    CreateDirectionalAnimationLayer(validSet.Layer)));
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException(
                    $"Prototype-animation weapon {validSet.WeaponIndex} is invalid.",
                    exception);
            }
        }

        return new GameSpriteArchiveData(
            sprites,
            palettes,
            spriteLinks,
            directionalAnimationSets,
            prototypeAnimationSets);
    }

    /// <summary>
    /// Converts one deserialized directional animation set.
    /// </summary>
    /// <param name="document">The directional animation set document.</param>
    /// <returns>The validated runtime-independent set.</returns>
    private static GameSpriteDirectionalAnimationSet CreateDirectionalAnimationSet(
        DirectionalAnimationSetDocument document)
    {
        if (document.Primary is null)
        {
            throw new InvalidDataException(
                $"Directional-animation definition {document.DefinitionId} has no primary layer.");
        }

        try
        {
            return new GameSpriteDirectionalAnimationSet(
                document.DefinitionId,
                CreateDirectionalAnimationLayer(document.Primary),
                document.Secondary is null
                    ? null
                    : CreateDirectionalAnimationLayer(document.Secondary));
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException(
                $"Directional-animation definition {document.DefinitionId} is invalid.",
                exception);
        }
    }

    /// <summary>
    /// Converts one deserialized directional animation layer.
    /// </summary>
    /// <param name="document">The layer document.</param>
    /// <returns>The validated layer.</returns>
    private static GameSpriteDirectionalAnimationLayer CreateDirectionalAnimationLayer(
        DirectionalAnimationLayerDocument document)
    {
        if (document.Banks is null)
        {
            throw new InvalidDataException(
                $"Directional animation layer for sprite {document.SpriteId} has no banks.");
        }

        GameSpriteDirectionalAnimationBank[] banks = document.Banks.Select(bank =>
        {
            DirectionalAnimationBankDocument validBank = bank
                ?? throw new InvalidDataException(
                    $"Directional animation layer for sprite {document.SpriteId} contains a null bank.");
            if (validBank.AnimationIndicesByDirection is null)
            {
                throw new InvalidDataException(
                    $"Directional animation layer for sprite {document.SpriteId} has an incomplete bank.");
            }

            return new GameSpriteDirectionalAnimationBank(
                validBank.State,
                validBank.AnimationIndicesByDirection);
        }).ToArray();
        return new GameSpriteDirectionalAnimationLayer(document.SpriteId, banks);
    }

    /// <summary>
    /// Converts one deserialized palette document into CPU-side palette data.
    /// </summary>
    /// <param name="document">The palette document to convert.</param>
    /// <returns>The converted palette data.</returns>
    private static GameSpritePalette CreatePalette(PaletteDocument document)
    {
        if (document.Colors is null)
        {
            throw new InvalidDataException($"Palette '{document.Id}' has no color collection.");
        }

        uint[] colors = document.Colors.Select(GameSpriteArchiveJson.ParseColor).ToArray();
        return new GameSpritePalette(
            document.Id,
            document.PaletteSet,
            document.Faction,
            document.PlayerColor,
            colors);
    }

    /// <summary>
    /// Converts one deserialized sprite document into CPU-side sprite data.
    /// </summary>
    /// <param name="document">The sprite document to convert.</param>
    /// <param name="pngData">The encoded sprite PNG.</param>
    /// <returns>The converted sprite data.</returns>
    private static GameSpriteData CreateSpriteData(SpriteDocument document, byte[] pngData)
    {
        if (document.Animations is null || document.DirectionTables is null)
        {
            throw new InvalidDataException($"Sprite {document.Id} has missing animation metadata.");
        }

        GameSpriteAnimation[] animations = document.Animations.Select(animation =>
            CreateAnimation(
                animation ?? throw new InvalidDataException($"Sprite {document.Id} contains a null animation.")))
            .ToArray();
        GameSpriteDirectionTable[] directionTables = document.DirectionTables.Select(table =>
        {
            DirectionTableDocument validTable = table
                ?? throw new InvalidDataException($"Sprite {document.Id} contains a null direction table.");
            if (validTable.AnimationIndicesByDirection is null)
            {
                throw new InvalidDataException($"Sprite {document.Id} has an incomplete direction table.");
            }

            return new GameSpriteDirectionTable(validTable.Index, validTable.AnimationIndicesByDirection);
        }).ToArray();

        return new GameSpriteData(
            document.Id,
            document.Name,
            document.Category,
            document.Faction,
            document.ImageWidth,
            document.ImageHeight,
            pngData,
            animations,
            directionTables);
    }

    /// <summary>
    /// Converts one deserialized animation document into CPU-side animation data.
    /// </summary>
    /// <param name="document">The animation document to convert.</param>
    /// <returns>The converted animation data.</returns>
    private static GameSpriteAnimation CreateAnimation(AnimationDocument document)
    {
        if (document.Frames is null)
        {
            throw new InvalidDataException($"Animation {document.Index} has no frame collection.");
        }

        GameSpriteFrame[] frames = document.Frames.Select(frame =>
            CreateFrame(
                frame ?? throw new InvalidDataException($"Animation {document.Index} contains a null frame.")))
            .ToArray();
        return new GameSpriteAnimation(
            document.Index,
            document.SequenceOffset,
            document.TimingRaw,
            document.Terminator,
            frames);
    }

    /// <summary>
    /// Converts one deserialized frame document into CPU-side frame data.
    /// </summary>
    /// <param name="document">The frame document to convert.</param>
    /// <returns>The converted frame data.</returns>
    private static GameSpriteFrame CreateFrame(FrameDocument document)
    {
        if (document.CollisionBoxes is null ||
            document.AttachmentPoints is null ||
            document.PaletteSelections is null)
        {
            throw new InvalidDataException($"Frame {document.Index} has incomplete metadata.");
        }

        return new GameSpriteFrame(
            document.Index,
            new Rectangle(document.X, document.Y, document.Width, document.Height),
            document.OriginX,
            document.OriginY,
            document.CollisionBoxes,
            document.AttachmentPoints,
            document.PaletteSelections.Select(selection =>
            {
                if (selection is null || selection.PaletteIds is null)
                {
                    throw new InvalidDataException($"Frame {document.Index} has an incomplete palette selection.");
                }

                return new GameSpritePaletteSelection(
                    selection.Role,
                    selection.Binding,
                    selection.PaletteIds);
            }));
    }

    /// <summary>
    /// Validates either homogeneous PNG archive data or homogeneous direct indexed runtime data.
    /// </summary>
    /// <param name="data">The runtime data to validate.</param>
    private static void ValidateRuntimeData(GameSpriteArchiveData data)
    {
        bool containsPng = data.Sprites.Any(sprite => sprite.HasPngData);
        bool containsIndexed = data.Sprites.Any(sprite => !sprite.HasPngData);
        if (containsPng && containsIndexed)
        {
            throw new InvalidDataException("Sprite data cannot mix PNG sheets and direct indexed frames.");
        }

        if (containsPng || data.Sprites.Count == 0)
        {
            GameSpriteArchiveSaver.ValidateArchiveData(data);
            return;
        }

        GameSpriteArchiveSaver.ValidateRuntimeData(data);
    }

    /// <summary>Opens indexed sprite frames for offline measurement without a graphics device.</summary>
    internal static GameSpriteArchive LoadIndexed(GameSpriteArchiveData data)
    {
        ValidateRuntimeData(data);
        return CreateRuntimeArchive(null, data);
    }

    /// <summary>
    /// Creates MonoGame sprite textures from validated CPU-side archive data.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    /// <param name="data">The validated archive data.</param>
    /// <returns>The loaded runtime archive.</returns>
    private static GameSpriteArchive CreateRuntimeArchive(
        GraphicsDevice? graphicsDevice,
        GameSpriteArchiveData data)
    {
        var createdTextures = new List<Texture2D>();
        try
        {
            var palettes = data.Palettes.ToDictionary(
                palette => palette.Id,
                StringComparer.Ordinal);

            var sprites = new Dictionary<int, GameSprite>();
            foreach (GameSpriteData source in data.Sprites)
            {
                if (!source.HasPngData)
                {
                    var indexedFramePixels = new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>();
                    foreach (GameSpriteFrame frame in source.Animations.SelectMany(animation => animation.Frames))
                    {
                        if (!source.TryGetIndexedPixels(frame, out ReadOnlyMemory<byte> pixels))
                        {
                            throw new InvalidDataException(
                                $"Indexed sprite {source.Id} is missing pixels for frame {frame.Index}.");
                        }

                        indexedFramePixels.Add(frame, pixels);
                    }

                    sprites.Add(source.Id, new GameSprite(
                        source.Id,
                        source.Name,
                        source.Category,
                        source.Faction,
                        source.Animations,
                        source.DirectionTables,
                        indexedFramePixels));
                    continue;
                }

                if (graphicsDevice is null)
                {
                    throw new InvalidDataException("Offline calibration requires indexed sprite frames.");
                }

                Texture2D texture;
                using (var imageStream = new MemoryStream(source.PngData, writable: false))
                {
                    texture = Texture2D.FromStream(graphicsDevice, imageStream);
                }

                createdTextures.Add(texture);
                sprites.Add(source.Id, new GameSprite(
                    source.Id,
                    source.Name,
                    source.Category,
                    source.Faction,
                    texture,
                    source.Animations,
                    source.DirectionTables));
            }

            return new GameSpriteArchive(
                sprites,
                palettes,
                data.SpriteLinks,
                data.DirectionalAnimationSets,
                data.PrototypeAnimationSets);
        }
        catch
        {
            foreach (Texture2D texture in createdTextures)
            {
                texture.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Validates the CCS manifest identity and version.
    /// </summary>
    /// <param name="manifest">The manifest to validate.</param>
    private static void ValidateManifest(SpriteArchiveManifestDocument manifest)
    {
        if (!string.Equals(manifest.Format, GameSpriteArchiveFileFormat.FormatIdentifier, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Unknown CCS format identifier '{manifest.Format}'.");
        }

        if (manifest.Version != GameSpriteArchiveFileFormat.CurrentVersion)
        {
            throw new NotSupportedException(
                $"CCS format version {manifest.Version} is not supported. " +
                $"Supported version: {GameSpriteArchiveFileFormat.CurrentVersion}.");
        }
    }

    /// <summary>
    /// Ensures that the ZIP archive contains only the declared CCS entries.
    /// </summary>
    /// <param name="archive">The ZIP archive to inspect.</param>
    /// <param name="sprites">The declared sprites.</param>
    private static void ValidateEntrySet(ZipArchive archive, IReadOnlyList<GameSpriteData> sprites)
    {
        var expected = new HashSet<string>(StringComparer.Ordinal)
        {
            GameSpriteArchiveFileFormat.ManifestEntryName,
            GameSpriteArchiveFileFormat.SpritesEntryName,
            GameSpriteArchiveFileFormat.PalettesEntryName,
            GameSpriteArchiveFileFormat.SpriteLinksEntryName,
            GameSpriteArchiveFileFormat.DirectionalAnimationsEntryName,
            GameSpriteArchiveFileFormat.PrototypeAnimationsEntryName,
        };
        foreach (GameSpriteData sprite in sprites)
        {
            expected.Add(GameSpriteArchiveFileFormat.GetSpriteImageEntryName(sprite.Id));
        }

        if (archive.Entries.Count != expected.Count || archive.Entries.Any(entry => !expected.Contains(entry.FullName)))
        {
            throw new InvalidDataException("The CCS archive contains missing, duplicate, or undeclared entries.");
        }
    }

    /// <summary>
    /// Finds exactly one required ZIP entry and validates its uncompressed size.
    /// </summary>
    /// <param name="archive">The ZIP archive to search.</param>
    /// <param name="entryName">The exact entry name.</param>
    /// <param name="maximumSize">The maximum accepted uncompressed size.</param>
    /// <returns>The validated ZIP entry.</returns>
    private static ZipArchiveEntry GetRequiredEntry(
        ZipArchive archive,
        string entryName,
        long maximumSize)
    {
        ZipArchiveEntry? entry = null;
        foreach (ZipArchiveEntry candidate in archive.Entries)
        {
            if (!string.Equals(candidate.FullName, entryName, StringComparison.Ordinal))
            {
                continue;
            }

            if (entry is not null)
            {
                throw new InvalidDataException($"The CCS archive must contain exactly one '{entryName}' entry.");
            }

            entry = candidate;
        }
        if (entry is null)
        {
            throw new InvalidDataException($"The CCS archive must contain exactly one '{entryName}' entry.");
        }

        if (entry.Length <= 0 || entry.Length > maximumSize)
        {
            throw new InvalidDataException(
                $"The archive entry '{entryName}' has an invalid uncompressed size of {entry.Length} bytes.");
        }

        return entry;
    }

    /// <summary>
    /// Deserializes one strict CCS JSON entry.
    /// </summary>
    /// <typeparam name="T">The JSON document type.</typeparam>
    /// <param name="entry">The ZIP entry to deserialize.</param>
    /// <returns>The deserialized document.</returns>
    private static T ReadJsonEntry<T>(ZipArchiveEntry entry)
    {
        try
        {
            using Stream stream = entry.Open();
            return JsonSerializer.Deserialize<T>(stream, GameSpriteArchiveJson.Options)
                ?? throw new InvalidDataException($"The archive entry '{entry.FullName}' is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"The archive entry '{entry.FullName}' does not contain valid CCS JSON data.",
                exception);
        }
    }

    /// <summary>
    /// Reads one complete binary ZIP entry into memory.
    /// </summary>
    /// <param name="entry">The ZIP entry to read.</param>
    /// <returns>The entry bytes.</returns>
    private static byte[] ReadEntryBytes(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var buffer = new MemoryStream(checked((int)entry.Length));
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
