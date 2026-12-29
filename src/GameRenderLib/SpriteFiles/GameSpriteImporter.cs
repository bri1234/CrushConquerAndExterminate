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

using GameAssetFormatsLib;
using GameAssetFormatsLib.MobdFormat;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GameCoreLib.SpriteFiles;

/// <summary>Converts a gamesprt LPK archive and its palettes into CCS or direct runtime data.</summary>
public sealed class GameSpriteImporter
{
    private const int PaletteColorCount = 256;
    /// <summary>
    /// Imports sprites using the default CCS import options.
    /// </summary>
    /// <param name="gamesprtPath">The path to <c>gamesprt.lpk</c>.</param>
    /// <param name="palettesDirectory">The directory containing the palette files.</param>
    /// <returns>The imported archive data.</returns>
    public GameSpriteArchiveData Import(string gamesprtPath, string palettesDirectory)
    {
        return Import(gamesprtPath, palettesDirectory, new GameSpriteImportOptions());
    }

    /// <summary>
    /// Imports sprites using explicitly supplied CCS import options.
    /// </summary>
    /// <param name="gamesprtPath">The path to <c>gamesprt.lpk</c>.</param>
    /// <param name="palettesDirectory">The directory containing the palette files.</param>
    /// <param name="options">The import options.</param>
    /// <returns>The imported archive data.</returns>
    public GameSpriteArchiveData Import(
        string gamesprtPath,
        string palettesDirectory,
        GameSpriteImportOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gamesprtPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(palettesDirectory);
        ArgumentNullException.ThrowIfNull(options);
        ValidateOptions(options);

        var unitPalettes = new UnitsColorPalettes(palettesDirectory);
        IReadOnlyList<MobdSprite> sourceSprites = MobdSpriteList.ReadSpriteListFromContainer(
            gamesprtPath,
            options.DirectionCounts,
            options.ExcludedSpriteIds);

        var palettesById = new Dictionary<string, GameSpritePalette>(StringComparer.Ordinal);
        AddExternalPalettes(palettesById, unitPalettes);
        var paletteIdByContent = new Dictionary<string, string>(StringComparer.Ordinal);
        var paletteIdsBySource = new Dictionary<(int SpriteId, int PalettePosition, GameSpritePaletteBinding Binding), string[]>();
        foreach (GameSpritePalette palette in palettesById.Values)
        {
            paletteIdByContent.TryAdd(GetPaletteContentKey(palette), palette.Id);
        }

        var sprites = new List<GameSpriteData>(sourceSprites.Count);
        foreach (MobdSprite sourceSprite in sourceSprites)
        {
            sprites.Add(ImportSprite(
                sourceSprite,
                options,
                palettesById,
                paletteIdByContent,
                paletteIdsBySource));
        }

        return new GameSpriteArchiveData(
            sprites.OrderBy(sprite => sprite.Id),
            palettesById.Values.OrderBy(palette => palette.Id, StringComparer.Ordinal),
            [],
            [],
            []);
    }

    /// <summary>
    /// Imports sprites as palette-indexed frame buffers without creating PNG sprite sheets.
    /// </summary>
    /// <param name="gamesprtPath">The path to <c>gamesprt.lpk</c>.</param>
    /// <param name="palettesDirectory">The directory containing the palette files.</param>
    /// <returns>The imported runtime data backed entirely by RAM.</returns>
    public GameSpriteArchiveData ImportIndexed(string gamesprtPath, string palettesDirectory)
    {
        return ImportIndexed(gamesprtPath, palettesDirectory, new GameSpriteImportOptions());
    }

    /// <summary>
    /// Imports sprites as palette-indexed frame buffers using explicitly supplied options.
    /// </summary>
    /// <param name="gamesprtPath">The path to <c>gamesprt.lpk</c>.</param>
    /// <param name="palettesDirectory">The directory containing the palette files.</param>
    /// <param name="options">The import options.</param>
    /// <returns>The imported runtime data backed entirely by RAM.</returns>
    public GameSpriteArchiveData ImportIndexed(
        string gamesprtPath,
        string palettesDirectory,
        GameSpriteImportOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gamesprtPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(palettesDirectory);
        ArgumentNullException.ThrowIfNull(options);
        ValidateOptions(options);

        var unitPalettes = new UnitsColorPalettes(palettesDirectory);
        IReadOnlyList<MobdSprite> sourceSprites = MobdSpriteList.ReadSpriteListFromContainer(
            gamesprtPath,
            options.DirectionCounts,
            options.ExcludedSpriteIds);

        var palettesById = new Dictionary<string, GameSpritePalette>(StringComparer.Ordinal);
        AddExternalPalettes(palettesById, unitPalettes);
        var paletteIdByContent = new Dictionary<string, string>(StringComparer.Ordinal);
        var paletteIdsBySource = new Dictionary<(int SpriteId, int PalettePosition, GameSpritePaletteBinding Binding), string[]>();
        foreach (GameSpritePalette palette in palettesById.Values)
        {
            paletteIdByContent.TryAdd(GetPaletteContentKey(palette), palette.Id);
        }

        var sprites = new List<GameSpriteData>(sourceSprites.Count);
        foreach (MobdSprite sourceSprite in sourceSprites)
        {
            sprites.Add(ImportIndexedSprite(
                sourceSprite,
                options,
                palettesById,
                paletteIdByContent,
                paletteIdsBySource));
        }

        return new GameSpriteArchiveData(
            sprites.OrderBy(sprite => sprite.Id),
            palettesById.Values.OrderBy(palette => palette.Id, StringComparer.Ordinal),
            [],
            [],
            []);
    }

    /// <summary>
    /// Imports one MOBD sprite and all of its animations.
    /// </summary>
    /// <param name="source">The source MOBD sprite.</param>
    /// <param name="options">The active import options.</param>
    /// <param name="palettesById">The palette collection updated during import.</param>
    /// <param name="paletteIdByContent">The palette identifiers keyed by provenance and color content.</param>
    /// <returns>The imported sprite data.</returns>
    private static GameSpriteData ImportSprite(
        MobdSprite source,
        GameSpriteImportOptions options,
        IDictionary<string, GameSpritePalette> palettesById,
        IDictionary<string, string> paletteIdByContent,
        IDictionary<(int SpriteId, int PalettePosition, GameSpritePaletteBinding Binding), string[]> paletteIdsBySource)
    {
        GameSpriteFaction faction = SpriteClassifier.ClassifyFaction(source.SpriteId);
        GameSpriteCategory category = options.SpriteClassifier.Classify(source.SpriteId);
        var sheet = SpriteSheetBuilder.Build(
            source,
            options.MaximumSheetDimension);

        var animations = new List<GameSpriteAnimation>(source.AnimationList.Count);
        for (int animationListIndex = 0;
             animationListIndex < source.AnimationList.Count;
             animationListIndex++)
        {
            MobdAnimation sourceAnimation = source.AnimationList[animationListIndex];
            var frames = new List<GameSpriteFrame>(sourceAnimation.FrameList.Count);
            for (int frameIndex = 0; frameIndex < sourceAnimation.FrameList.Count; frameIndex++)
            {
                MobdFrame sourceFrame = sourceAnimation.FrameList[frameIndex];
                GameSpritePaletteSelection[] paletteSelections = GetFramePaletteSelections(
                    source,
                    sourceAnimation,
                    sourceFrame,
                    faction,
                    palettesById,
                    paletteIdByContent,
                    paletteIdsBySource);

                frames.Add(CreateFrameData(
                    sourceFrame,
                    sheet.FrameRectangles[(animationListIndex, frameIndex)],
                    paletteSelections));
            }

            animations.Add(new GameSpriteAnimation(
                sourceAnimation.AnimationIndex,
                sourceAnimation.SequenceOffset,
                sourceAnimation.TimingRaw,
                sourceAnimation.Terminator,
                frames));
        }

        GameSpriteDirectionTable[] directionTables = source.DirectionTableList
            .Select(table => new GameSpriteDirectionTable(
                table.DirectionTableIndex,
                table.AnimationIndicesByDirection))
            .ToArray();

        return new GameSpriteData(
            source.SpriteId,
            source.SpriteName,
            category,
            faction,
            sheet.Width,
            sheet.Height,
            sheet.PngData,
            animations,
            directionTables);
    }

    /// <summary>
    /// Imports one MOBD sprite while retaining its decompressed palette indices directly.
    /// </summary>
    /// <param name="source">The source MOBD sprite.</param>
    /// <param name="options">The active import options.</param>
    /// <param name="palettesById">The palette collection updated during import.</param>
    /// <param name="paletteIdByContent">Palette identifiers keyed by color content.</param>
    /// <param name="paletteIdsBySource">Palette identifiers keyed by their LPK source location.</param>
    /// <returns>The imported sprite backed by indexed frame pixels.</returns>
    private static GameSpriteData ImportIndexedSprite(
        MobdSprite source,
        GameSpriteImportOptions options,
        IDictionary<string, GameSpritePalette> palettesById,
        IDictionary<string, string> paletteIdByContent,
        IDictionary<(int SpriteId, int PalettePosition, GameSpritePaletteBinding Binding), string[]> paletteIdsBySource)
    {
        GameSpriteFaction faction = SpriteClassifier.ClassifyFaction(source.SpriteId);
        GameSpriteCategory category = options.SpriteClassifier.Classify(source.SpriteId);
        var animations = new List<GameSpriteAnimation>(source.AnimationList.Count);
        var pixelsByFrame = new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>>();

        foreach (MobdAnimation sourceAnimation in source.AnimationList)
        {
            var frames = new List<GameSpriteFrame>(sourceAnimation.FrameList.Count);
            foreach (MobdFrame sourceFrame in sourceAnimation.FrameList)
            {
                GameSpritePaletteSelection[] paletteSelections = GetFramePaletteSelections(
                    source,
                    sourceAnimation,
                    sourceFrame,
                    faction,
                    palettesById,
                    paletteIdByContent,
                    paletteIdsBySource);
                var frame = CreateFrameData(
                    sourceFrame,
                    new Rectangle(0, 0, sourceFrame.Image.Width, sourceFrame.Image.Height),
                    paletteSelections);
                frames.Add(frame);
                pixelsByFrame.Add(frame, sourceFrame.Image.Pixels);
            }

            animations.Add(new GameSpriteAnimation(
                sourceAnimation.AnimationIndex,
                sourceAnimation.SequenceOffset,
                sourceAnimation.TimingRaw,
                sourceAnimation.Terminator,
                frames));
        }

        GameSpriteDirectionTable[] directionTables = source.DirectionTableList
            .Select(table => new GameSpriteDirectionTable(
                table.DirectionTableIndex,
                table.AnimationIndicesByDirection))
            .ToArray();

        return new GameSpriteData(
            source.SpriteId,
            source.SpriteName,
            category,
            faction,
            animations,
            directionTables,
            pixelsByFrame);
    }

    /// <summary>
    /// Converts one source frame into archive frame metadata.
    /// </summary>
    /// <param name="source">The source frame.</param>
    /// <param name="sourceRectangle">The frame placement in the sprite sheet.</param>
    /// <param name="paletteSelections">The palettes selected for each rendering role.</param>
    /// <returns>The imported frame data.</returns>
    private static GameSpriteFrame CreateFrameData(
        MobdFrame source,
        Rectangle sourceRectangle,
        IEnumerable<GameSpritePaletteSelection> paletteSelections)
    {
        GameSpriteCollisionBox[] collisionBoxes = source.CollisionBoxes
            .Select(box => new GameSpriteCollisionBox(
                box.CollisionType,
                box.MinX,
                box.MinY,
                box.MinZ,
                box.MaxX,
                box.MaxY,
                box.MaxZ))
            .ToArray();

        GameSpriteAttachmentPoint[] attachmentPoints = source.PointList
            .Select(point => new GameSpriteAttachmentPoint(point.Id, point.X, point.Y, point.Z))
            .ToArray();

        return new GameSpriteFrame(
            source.FrameIndex,
            sourceRectangle,
            source.OriginX,
            source.OriginY,
            collisionBoxes,
            attachmentPoints,
            paletteSelections);
    }

    /// <summary>
    /// Adds every external faction and player-color palette to the archive palette collection.
    /// </summary>
    /// <param name="target">The palette collection to update.</param>
    /// <param name="source">The imported external unit palettes.</param>
    private static void AddExternalPalettes(
        IDictionary<string, GameSpritePalette> target,
        UnitsColorPalettes source)
    {
        foreach (GameSpriteFaction faction in new[]
                 {
                     GameSpriteFaction.Remnants,
                     GameSpriteFaction.Ashborn,
                     GameSpriteFaction.Mechanoids,
                 })
        {
            Faction sourceFaction = ConvertFaction(faction);
            for (int playerColor = 0; playerColor < GameRules.PlayerColorCount; playerColor++)
            {
                AddPalette(target, CreatePalette(
                    GetExternalPaletteId(UnitsColorPalettes.SpriteBPaletteName, faction, playerColor),
                    "spriteb",
                    faction,
                    playerColor,
                    source.GetTeamPaletteRgb(sourceFaction, playerColor, UnitsColorPalettes.SpriteBPaletteName)));

                AddPalette(target, CreatePalette(
                    GetExternalPaletteId(UnitsColorPalettes.SpriteTPaletteName, faction, playerColor),
                    "spritet",
                    faction,
                    playerColor,
                    source.GetTeamPaletteRgb(sourceFaction, playerColor, UnitsColorPalettes.SpriteTPaletteName)));

            }
        }
    }

    /// <summary>Resolves the palettes needed by each use of one sprite frame.</summary>
    private static GameSpritePaletteSelection[] GetFramePaletteSelections(
        MobdSprite sprite,
        MobdAnimation animation,
        MobdFrame frame,
        GameSpriteFaction faction,
        IDictionary<string, GameSpritePalette> target,
        IDictionary<string, string> paletteIdByContent,
        IDictionary<(int SpriteId, int PalettePosition, GameSpritePaletteBinding Binding), string[]> paletteIdsBySource)
    {
        var selections = new List<GameSpritePaletteSelection>(3);
        AddSelection(GameSpritePaletteRole.Primary,
            GameSpritePaletteRuleCatalog.GetPrimaryBinding(sprite.SpriteId));

        if (GameSpritePaletteRuleCatalog.GetAlternateBinding(
                sprite.SpriteId, GameSpritePaletteRole.Effect) is
            GameSpritePaletteBinding alternate && alternate != selections[0].Binding)
        {
            AddSelection(GameSpritePaletteRole.Effect, alternate);
        }

        return selections.ToArray();

        void AddSelection(GameSpritePaletteRole role, GameSpritePaletteBinding binding)
        {
            // The mobile outpost has 256-color pixels but only a 16-color local table.
            // Its full index range needs the external player-color palette.
            if (binding == GameSpritePaletteBinding.LpkPlayerColor &&
                frame.ColorPalette.NumberOfColors < GameRules.PlayerColorCount * 16)
            {
                binding = frame.Image.RequiredTeamPaletteName == UnitsColorPalettes.SpriteTPaletteName
                    ? GameSpritePaletteBinding.SpriteT
                    : GameSpritePaletteBinding.SpriteB;
            }

            string[] ids = GetFramePaletteIds(
                sprite, animation, frame, binding, faction, target,
                paletteIdByContent, paletteIdsBySource);
            selections.Add(new GameSpritePaletteSelection(role, binding, ids));
        }
    }

    /// <summary>
    /// Resolves or creates the runtime palettes used by one frame.
    /// </summary>
    /// <param name="sprite">The source sprite.</param>
    /// <param name="animation">The source animation.</param>
    /// <param name="frame">The source frame.</param>
    /// <param name="faction">The converted sprite faction.</param>
    /// <param name="target">The palette collection to update.</param>
    /// <param name="paletteIdByContent">The palette identifiers keyed by provenance and color content.</param>
    /// <returns>The palette identifiers used by the binding.</returns>
    private static string[] GetFramePaletteIds(
        MobdSprite sprite,
        MobdAnimation animation,
        MobdFrame frame,
        GameSpritePaletteBinding paletteBinding,
        GameSpriteFaction faction,
        IDictionary<string, GameSpritePalette> target,
        IDictionary<string, string> paletteIdByContent,
        IDictionary<(int SpriteId, int PalettePosition, GameSpritePaletteBinding Binding), string[]> paletteIdsBySource)
    {
        var sourceKey = (sprite.SpriteId, frame.ColorPalette.PalettePosition, paletteBinding);
        if (paletteIdsBySource.TryGetValue(sourceKey, out string[]? cachedPaletteIds))
        {
            return cachedPaletteIds;
        }

        string set = GetLocalPaletteSet(sprite.SpriteId, animation.AnimationIndex, frame.FrameIndex);
        if (paletteBinding == GameSpritePaletteBinding.LpkDefault)
        {
            string sourcePaletteId = $"{set}/source";
            GameSpritePalette sourcePalette = CreatePalette(
                sourcePaletteId,
                set,
                faction,
                playerColor: null,
                frame.ColorPalette.ColorsRgb.Span);
            string[] defaultPaletteIds = [InternPalette(target, paletteIdByContent, sourcePalette)];
            paletteIdsBySource.Add(sourceKey, defaultPaletteIds);
            return defaultPaletteIds;
        }

        int colorCount = faction == GameSpriteFaction.None &&
            paletteBinding is (GameSpritePaletteBinding.SpriteT or GameSpritePaletteBinding.SpriteB)
                ? 3 * GameRules.PlayerColorCount
                : GameRules.PlayerColorCount;
        var paletteIds = new string[colorCount];
        for (int playerColor = 0; playerColor < paletteIds.Length; playerColor++)
        {
            if (paletteBinding is GameSpritePaletteBinding.SpriteT or GameSpritePaletteBinding.SpriteB)
            {
                string paletteName = paletteBinding == GameSpritePaletteBinding.SpriteT
                    ? UnitsColorPalettes.SpriteTPaletteName
                    : UnitsColorPalettes.SpriteBPaletteName;
                GameSpriteFaction paletteFaction = faction == GameSpriteFaction.None
                    ? (GameSpriteFaction)((int)GameSpriteFaction.Remnants +
                        playerColor / GameRules.PlayerColorCount)
                    : faction;
                int colorIndex = playerColor % GameRules.PlayerColorCount;
                paletteIds[playerColor] = GetExternalPaletteId(paletteName, paletteFaction, colorIndex);
                continue;
            }

            string paletteId = $"{set}/player-{playerColor}";
            uint[] colors = GetLocalPlayerPaletteColors(frame, playerColor);
            GameSpritePalette palette = CreatePalette(paletteId, set, faction, playerColor, colors);
            paletteIds[playerColor] = InternPalette(target, paletteIdByContent, palette);
        }

        paletteIdsBySource.Add(sourceKey, paletteIds);
        return paletteIds;
    }

    /// <summary>
    /// Selects one 16-color player block from a frame-local palette.
    /// </summary>
    /// <param name="frame">The source frame containing local palette blocks.</param>
    /// <param name="playerColor">The zero-based player-color identifier.</param>
    /// <returns>The selected colors in <c>0x00RRGGBB</c> format.</returns>
    private static uint[] GetLocalPlayerPaletteColors(MobdFrame frame, int playerColor)
    {
        const int colorsPerPlayer = 16;
        int start = checked(playerColor * colorsPerPlayer);
        ReadOnlySpan<uint> colors = frame.ColorPalette.ColorsRgb.Span;
        if (start > colors.Length - colorsPerPlayer)
        {
            throw new InvalidDataException(
                $"Sprite {frame.SpriteId} frame {frame.FrameIndex} has an incomplete local team palette.");
        }

        return colors.Slice(start, colorsPerPlayer).ToArray();
    }

    /// <summary>
    /// Creates one padded 256-entry ARGB palette.
    /// </summary>
    /// <param name="id">The unique palette identifier.</param>
    /// <param name="paletteSet">The logical palette set.</param>
    /// <param name="faction">The associated faction.</param>
    /// <param name="playerColor">The optional player-color identifier.</param>
    /// <param name="colorsRgb">The source colors in <c>0x00RRGGBB</c> format.</param>
    /// <returns>The archive palette data.</returns>
    private static GameSpritePalette CreatePalette(
        string id,
        string paletteSet,
        GameSpriteFaction faction,
        int? playerColor,
        ReadOnlySpan<uint> colorsRgb)
    {
        var colorsArgb = new uint[PaletteColorCount];
        int colorCount = Math.Min(colorsArgb.Length, colorsRgb.Length);
        for (int index = 1; index < colorCount; index++)
        {
            colorsArgb[index] = 0xFF000000u | colorsRgb[index];
        }

        return new GameSpritePalette(id, paletteSet, faction, playerColor, colorsArgb);
    }

    /// <summary>
    /// Adds a palette and rejects conflicting data that uses the same identifier.
    /// </summary>
    /// <param name="target">The palette collection to update.</param>
    /// <param name="palette">The palette to add.</param>
    private static void AddPalette(
        IDictionary<string, GameSpritePalette> target,
        GameSpritePalette palette)
    {
        if (!target.TryAdd(palette.Id, palette) &&
            !target[palette.Id].ColorsArgb.SequenceEqual(palette.ColorsArgb))
        {
            throw new InvalidDataException($"Palette identifier '{palette.Id}' has conflicting colors.");
        }
    }

    /// <summary>
    /// Adds a palette only when its complete color table is not already stored.
    /// </summary>
    /// <param name="target">The palette collection to update.</param>
    /// <param name="paletteIdByContent">The existing palette identifiers keyed by provenance and color content.</param>
    /// <param name="palette">The candidate palette.</param>
    /// <returns>The existing or newly added palette identifier.</returns>
    private static string InternPalette(
        IDictionary<string, GameSpritePalette> target,
        IDictionary<string, string> paletteIdByContent,
        GameSpritePalette palette)
    {
        string contentKey = GetPaletteContentKey(palette);
        if (paletteIdByContent.TryGetValue(contentKey, out string? existingId))
        {
            return existingId;
        }

        AddPalette(target, palette);
        paletteIdByContent.Add(contentKey, palette.Id);
        return palette.Id;
    }

    /// <summary>
    /// Computes a stable identity key for a palette and its provenance.
    /// </summary>
    /// <param name="palette">The palette whose colors are hashed.</param>
    /// <returns>The palette provenance followed by its uppercase hexadecimal color hash.</returns>
    private static string GetPaletteContentKey(GameSpritePalette palette)
    {
        byte[] bytes = new byte[checked(palette.ColorsArgb.Count * sizeof(uint))];
        for (int index = 0; index < palette.ColorsArgb.Count; index++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(
                bytes.AsSpan(index * sizeof(uint), sizeof(uint)),
                palette.ColorsArgb[index]);
        }

        string paletteSource = palette.PaletteSet.StartsWith("local/", StringComparison.Ordinal)
            ? "local"
            : palette.PaletteSet;
        string playerColor = palette.PlayerColor?.ToString() ?? "none";
        return $"{paletteSource}\0{palette.Faction}\0{playerColor}\0{Convert.ToHexString(SHA256.HashData(bytes))}";
    }

    /// <summary>
    /// Gets a stable external-palette identifier.
    /// </summary>
    /// <param name="paletteName">The palette file name.</param>
    /// <param name="faction">The palette faction.</param>
    /// <param name="playerColor">The palette player-color identifier.</param>
    /// <returns>The stable palette identifier.</returns>
    private static string GetExternalPaletteId(
        string paletteName,
        GameSpriteFaction faction,
        int playerColor)
    {
        string set = string.Equals(paletteName, UnitsColorPalettes.SpriteTPaletteName, StringComparison.Ordinal)
            ? "spritet"
            : "spriteb";
        return $"{set}/{GetFactionToken(faction)}/{playerColor}";
    }

    /// <summary>
    /// Gets a stable palette-set identifier for one embedded frame palette.
    /// </summary>
    /// <param name="spriteId">The source sprite identifier.</param>
    /// <param name="animationIndex">The source animation index.</param>
    /// <param name="frameIndex">The source frame index.</param>
    /// <returns>The stable local palette-set identifier.</returns>
    private static string GetLocalPaletteSet(int spriteId, int animationIndex, int frameIndex)
    {
        return $"local/{spriteId:D6}/{animationIndex:D4}/{frameIndex:D4}";
    }

    /// <summary>
    /// Gets the lowercase archive token for a faction.
    /// </summary>
    /// <param name="faction">The faction to convert.</param>
    /// <returns>The archive token.</returns>
    private static string GetFactionToken(GameSpriteFaction faction)
    {
        return faction switch
        {
            GameSpriteFaction.Remnants => "remnants",
            GameSpriteFaction.Ashborn => "ashborn",
            GameSpriteFaction.Mechanoids => "mechanoids",
            _ => "none",
        };
    }

    /// <summary>
    /// Converts a CCS faction into an import-library faction.
    /// </summary>
    /// <param name="faction">The CCS faction.</param>
    /// <returns>The matching import-library faction.</returns>
    private static Faction ConvertFaction(GameSpriteFaction faction)
    {
        return faction switch
        {
            GameSpriteFaction.Remnants => Faction.Remnants,
            GameSpriteFaction.Ashborn => Faction.Ashborn,
            GameSpriteFaction.Mechanoids => Faction.Mechanoids,
            _ => throw new ArgumentOutOfRangeException(nameof(faction)),
        };
    }

    /// <summary>
    /// Validates all import options before reading source files.
    /// </summary>
    /// <param name="options">The options to validate.</param>
    private static void ValidateOptions(GameSpriteImportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options.DirectionCounts);
        ArgumentNullException.ThrowIfNull(options.SpriteClassifier);
        if (options.DirectionCounts.Count == 0)
        {
            throw new ArgumentException("At least one direction-table size is required.", nameof(options));
        }

        if (options.MaximumSheetDimension <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "The maximum sheet dimension must be positive.");
        }
    }
}
