/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Text.Json;
using System.Text.Json.Serialization;
using GameCoreLib.Buildings;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameSpriteExportApp;

/// <summary>Exports original-size entity frames with faction colors and modeling metadata.</summary>
internal static class UnitSpriteExporter
{
    private static readonly GameSpriteFaction[] Factions =
        [GameSpriteFaction.Ashborn, GameSpriteFaction.Remnants, GameSpriteFaction.Mechanoids];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Exports entity animations and components into faction directories with a JSON index.</summary>
    /// <param name="data">The original sprites loaded through the indexed import path.</param>
    /// <param name="outputDirectory">The destination for PNG frames and per-sprite metadata.</param>
    /// <returns>The total number of written PNG files.</returns>
    internal static int Export(GameSpriteArchiveData data, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        HashSet<int> entitySpriteIds = GetEntitySpriteIds(data);
        Dictionary<string, GameSpritePalette> palettes = data.Palettes.ToDictionary(palette => palette.Id);
        int frameCount = 0;
        var exportedSprites = new List<(GameSpriteData Sprite, GameSpriteFaction Faction)>();

        foreach (GameSpriteFaction faction in Factions)
        {
            string factionDirectory = Path.Combine(outputDirectory, faction.ToString());
            Directory.CreateDirectory(factionDirectory);

            foreach (GameSpriteData sprite in data.Sprites.OrderBy(sprite => sprite.Id))
            {
                if (!entitySpriteIds.Contains(sprite.Id) ||
                    sprite.Faction != faction && sprite.Faction != GameSpriteFaction.None)
                {
                    continue;
                }

                string spriteDirectory = Path.Combine(factionDirectory, $"sprite-{sprite.Id:D3}");
                Directory.CreateDirectory(spriteDirectory);
                frameCount += ExportSprite(sprite, faction, palettes, spriteDirectory);
                WriteMetadata(data, sprite, faction, spriteDirectory);
                exportedSprites.Add((sprite, faction));
            }
        }

        SpriteExportIndex.Write(data, exportedSprites, outputDirectory);
        return frameCount;
    }

    /// <summary>Collects units, buildings, defensive structures, and their separate components.</summary>
    /// <param name="data">The archive containing additional vehicle components and module mappings.</param>
    /// <returns>The distinct entity and component sprite identifiers.</returns>
    private static HashSet<int> GetEntitySpriteIds(GameSpriteArchiveData data)
    {
        var ids = new HashSet<int>();
        foreach (UnitDefinition definition in UnitDefinitionCatalog.All.Concat(UnitDefinitionCatalog.BunkerUnits))
        {
            ids.Add(definition.SpriteId);
            if (definition.SecondarySpriteId is int secondarySpriteId)
            {
                ids.Add(secondarySpriteId);
            }
        }

        foreach (GameSpriteData sprite in data.Sprites)
        {
            if (sprite.Category is GameSpriteCategory.Vehicle or GameSpriteCategory.Aircraft)
            {
                ids.Add(sprite.Id);
            }
        }

        foreach (BuildingDefinition building in BuildingDefinitionCatalog.All)
        {
            ids.Add(building.SpriteId);
            if (building.SecondarySpriteId is int secondarySpriteId)
            {
                ids.Add(secondarySpriteId);
            }
        }

        foreach (GameSpritePrototypeAnimationSet prototype in data.PrototypeAnimationSets)
        {
            ids.Add(prototype.Layer.SpriteId);
        }

        return ids;
    }

    /// <summary>Applies the selected faction palette and writes each animation frame separately.</summary>
    /// <param name="sprite">The unit or unit-component sprite.</param>
    /// <param name="faction">The faction used for shared sprites and team-color selection.</param>
    /// <param name="palettes">The imported palettes keyed by identifier.</param>
    /// <param name="spriteDirectory">The destination for this sprite.</param>
    /// <returns>The number of written frames.</returns>
    private static int ExportSprite(
        GameSpriteData sprite,
        GameSpriteFaction faction,
        IReadOnlyDictionary<string, GameSpritePalette> palettes,
        string spriteDirectory)
    {
        int frameCount = 0;
        foreach (GameSpriteAnimation animation in sprite.Animations)
        {
            string animationDirectory = Path.Combine(spriteDirectory, $"animation-{animation.Index:D3}");
            Directory.CreateDirectory(animationDirectory);

            foreach (GameSpriteFrame frame in animation.Frames)
            {
                string paletteId = frame.GetPaletteId(GetPlayerColor(faction), playerFaction: faction);
                byte[] png = CreateFramePng(sprite, frame, palettes[paletteId]);
                File.WriteAllBytes(Path.Combine(animationDirectory, $"frame-{frame.Index:D3}.png"), png);
                frameCount++;
            }
        }

        return frameCount;
    }

    /// <summary>Converts palette indices into RGBA samples and uses the existing PNG writer.</summary>
    /// <param name="sprite">The sprite that owns the frame pixels.</param>
    /// <param name="frame">The original-size frame to encode.</param>
    /// <param name="palette">The palette selected using the existing frame palette rules.</param>
    /// <returns>A PNG containing straight-alpha RGBA pixels.</returns>
    private static byte[] CreateFramePng(
        GameSpriteData sprite,
        GameSpriteFrame frame,
        GameSpritePalette palette)
    {
        if (!sprite.TryGetIndexedPixels(frame, out ReadOnlyMemory<byte> pixels))
        {
            throw new InvalidDataException($"Sprite {sprite.Id} has no indexed frame pixels.");
        }

        ReadOnlySpan<byte> indices = pixels.Span;
        var rgba = new byte[checked(indices.Length * 4)];
        for (int index = 0; index < indices.Length; index++)
        {
            uint argb = palette.ColorsArgb[indices[index]];
            int offset = index * 4;
            rgba[offset] = (byte)(argb >> 16);
            rgba[offset + 1] = (byte)(argb >> 8);
            rgba[offset + 2] = (byte)argb;
            rgba[offset + 3] = (byte)(argb >> 24);
        }

        return PngWriter.WriteRgba32(frame.SourceRectangle.Width, frame.SourceRectangle.Height, rgba);
    }

    /// <summary>Preserves frame origins, animation timing, direction mappings, and component links.</summary>
    /// <param name="data">The imported relationships and direction mappings.</param>
    /// <param name="sprite">The exported sprite.</param>
    /// <param name="faction">The faction palette used for this export.</param>
    /// <param name="spriteDirectory">The directory receiving metadata.json.</param>
    private static void WriteMetadata(
        GameSpriteArchiveData data,
        GameSpriteData sprite,
        GameSpriteFaction faction,
        string spriteDirectory)
    {
        var metadata = new
        {
            SpriteId = sprite.Id,
            sprite.Name,
            Models = SpriteExportIndex.GetModels(sprite.Id),
            Faction = faction,
            PlayerColor = GetPlayerColor(faction),
            sprite.DirectionTables,
            DirectionalAnimationSets = data.DirectionalAnimationSets.Where(
                set => set.Primary.SpriteId == sprite.Id || set.Secondary?.SpriteId == sprite.Id),
            PrototypeAnimationSets = data.PrototypeAnimationSets.Where(set => set.Layer.SpriteId == sprite.Id),
            SpriteLinks = data.SpriteLinks.Where(
                link => link.PrimarySpriteId == sprite.Id || link.SecondarySpriteId == sprite.Id),
            Animations = sprite.Animations.Select(animation => new
            {
                animation.Index,
                animation.SequenceOffset,
                animation.TimingRaw,
                animation.Terminator,
                Frames = animation.Frames.Select(frame => new
                {
                    frame.Index,
                    File = $"animation-{animation.Index:D3}/frame-{frame.Index:D3}.png",
                    Width = frame.SourceRectangle.Width,
                    Height = frame.SourceRectangle.Height,
                    frame.OriginX,
                    frame.OriginY,
                    PaletteId = frame.GetPaletteId(GetPlayerColor(faction), playerFaction: faction),
                    frame.AttachmentPoints,
                }),
            }),
        };

        File.WriteAllText(Path.Combine(spriteDirectory, "metadata.json"), JsonSerializer.Serialize(metadata, JsonOptions));
    }

    /// <summary>Selects the original team-color index: blue is zero, red is one, and yellow is two.</summary>
    /// <param name="faction">The faction whose fixed export color is requested.</param>
    /// <returns>The team-color index.</returns>
    internal static int GetPlayerColor(GameSpriteFaction faction) => faction switch
    {
        GameSpriteFaction.Ashborn => 1,
        GameSpriteFaction.Remnants => 0,
        GameSpriteFaction.Mechanoids => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(faction)),
    };
}
