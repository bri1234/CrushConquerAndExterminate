/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using GameCoreLib.Buildings;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameSpriteExportApp.Tests;

/// <summary>Checks exported colors, transparency, unit selection, and reconstruction metadata.</summary>
public sealed class UnitSpriteExporterTests
{
    /// <summary>Applies the required team color to every faction and retains straight alpha.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Ashborn, 60, 1)]
    [InlineData(GameSpriteFaction.Remnants, 212, 0)]
    [InlineData(GameSpriteFaction.Mechanoids, 138, 2)]
    public void ExportsFactionColorsAndOriginalPixels(GameSpriteFaction faction, int spriteId, int color)
    {
        GameSpriteData sprite = CreateSprite(spriteId, faction, GameSpriteCategory.Other);
        var data = CreateData([sprite]);
        WithDirectory(directory =>
        {
            Assert.Equal(1, UnitSpriteExporter.Export(data, directory));
            string path = Path.Combine(directory, faction.ToString(), $"sprite-{spriteId:D3}",
                "animation-003", "frame-002.png");
            byte[] pixels = ReadPngPixels(path);

            Assert.Equal(new byte[] { 0, 0, 0, 0 }, pixels[..4]);
            uint expected = TeamColors[color];
            Assert.Equal(new byte[] { (byte)(expected >> 16), (byte)(expected >> 8), (byte)expected, 255 },
                pixels[4..8]);
            Assert.Equal(new byte[] { 0x33, 0x22, 0x11, 0x80 }, pixels[8..12]);
        });
    }

    /// <summary>Includes units, buildings, and components while excluding standalone effects.</summary>
    [Fact]
    public void ExportsEntitiesAndTheirComponents()
    {
        GameSpriteData infantry = CreateSprite(212, GameSpriteFaction.Remnants, GameSpriteCategory.Other);
        GameSpriteData turret = CreateSprite(239, GameSpriteFaction.Remnants, GameSpriteCategory.Vehicle);
        GameSpriteData building = CreateSprite(182, GameSpriteFaction.Remnants, GameSpriteCategory.Building);
        GameSpriteData effect = CreateSprite(999, GameSpriteFaction.Remnants, GameSpriteCategory.Other);
        GameSpriteData module = CreateSprite(203, GameSpriteFaction.Remnants, GameSpriteCategory.Other);
        var prototype = new GameSpritePrototypeAnimationSet(0, new GameSpriteDirectionalAnimationLayer(203, []));
        var data = new GameSpriteArchiveData([infantry, turret, building, effect, module], CreatePalettes(), [], [], [prototype]);

        WithDirectory(directory =>
        {
            Assert.Equal(4, UnitSpriteExporter.Export(data, directory));
            Assert.True(Directory.Exists(Path.Combine(directory, "Remnants", "sprite-212")));
            Assert.True(Directory.Exists(Path.Combine(directory, "Remnants", "sprite-239")));
            Assert.True(Directory.Exists(Path.Combine(directory, "Remnants", "sprite-203")));
            Assert.True(Directory.Exists(Path.Combine(directory, "Remnants", "sprite-182")));
            Assert.False(Directory.Exists(Path.Combine(directory, "Remnants", "sprite-999")));
        });
    }

    /// <summary>Uses faction-specific palettes when exporting a bunker unit available to every faction.</summary>
    [Fact]
    public void ExportsSharedUnitsForEveryFaction()
    {
        GameSpriteData sprite = CreateSprite(258, GameSpriteFaction.None, GameSpriteCategory.Other,
            useFactionPalettes: true);
        WithDirectory(directory =>
        {
            Assert.Equal(3, UnitSpriteExporter.Export(CreateData([sprite]), directory));
            using JsonDocument index = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "index.json")));
            Assert.Equal(3, index.RootElement.GetProperty("SpriteCount").GetInt32());
            foreach (JsonElement entry in index.RootElement.GetProperty("Sprites").EnumerateArray())
            {
                Assert.Equal("Colossus", entry.GetProperty("Name").GetString());
                Assert.True(entry.GetProperty("SharedBetweenFactions").GetBoolean());
            }

            foreach (GameSpriteFaction faction in new[]
                { GameSpriteFaction.Ashborn, GameSpriteFaction.Remnants, GameSpriteFaction.Mechanoids })
            {
                string path = Path.Combine(directory, faction.ToString(), "sprite-258", "metadata.json");
                using JsonDocument metadata = JsonDocument.Parse(File.ReadAllText(path));
                string paletteId = metadata.RootElement.GetProperty("Animations")[0].GetProperty("Frames")[0]
                    .GetProperty("PaletteId").GetString()!;
                Assert.StartsWith($"{faction}-", paletteId);
            }
        });
    }

    /// <summary>Preserves alignment, timing, directional banks, and component relationships.</summary>
    [Fact]
    public void PreservesReconstructionMetadata()
    {
        GameSpriteData sprite = CreateSprite(226, GameSpriteFaction.Remnants, GameSpriteCategory.Vehicle);
        var layer = new GameSpriteDirectionalAnimationLayer(226,
            [new GameSpriteDirectionalAnimationBank(GameSpriteDirectionalAnimationState.Move,
                new int?[] { 3, null, 3, null, 3, null, 3, null })]);
        var set = new GameSpriteDirectionalAnimationSet(52, layer, new GameSpriteDirectionalAnimationLayer(239, []));
        var data = new GameSpriteArchiveData([sprite], CreatePalettes(), [new GameSpriteLink(52, 226, 239)], [set], []);

        WithDirectory(directory =>
        {
            UnitSpriteExporter.Export(data, directory);
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(
                Path.Combine(directory, "Remnants", "sprite-226", "metadata.json")));
            JsonElement root = document.RootElement;
            JsonElement animation = root.GetProperty("Animations")[0];
            JsonElement frame = animation.GetProperty("Frames")[0];

            Assert.Equal(-7, frame.GetProperty("OriginX").GetInt32());
            Assert.Equal(11, frame.GetProperty("OriginY").GetInt32());
            Assert.Equal(256u, animation.GetProperty("TimingRaw").GetUInt32());
            Assert.Equal(-1, animation.GetProperty("Terminator").GetInt32());
            Assert.Equal("animation-003/frame-002.png", frame.GetProperty("File").GetString());
            Assert.Equal(9, frame.GetProperty("AttachmentPoints")[0].GetProperty("X").GetInt32());
            Assert.Equal("Move", root.GetProperty("DirectionalAnimationSets")[0].GetProperty("Primary")
                .GetProperty("Banks")[0].GetProperty("State").GetString());
            Assert.Equal(239, root.GetProperty("SpriteLinks")[0].GetProperty("SecondarySpriteId").GetInt32());
            using JsonDocument index = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "index.json")));
            Assert.Equal(8, index.RootElement.GetProperty("Sprites")[0].GetProperty("DirectionCounts")[0].GetInt32());
        });
    }

    /// <summary>Uses entity names and precise model types instead of the coarse sprite category.</summary>
    [Theory]
    [InlineData(212, "Machine Gunner", "Infantry")]
    [InlineData(226, "Hover Buggy", "Vehicle")]
    [InlineData(180, "Falcon", "Aircraft")]
    [InlineData(188, "Outpost", "Building")]
    [InlineData(186, "Drill Rig", "Building")]
    [InlineData(217, "Sentry Gun", "DefenseTower")]
    [InlineData(218, "Sentry Gun", "DefenseTower")]
    [InlineData(249, "Barricade", "Wall")]
    [InlineData(250, "Force Wall", "Barrier")]
    [InlineData(195, "Small", "PrototypeChassis")]
    [InlineData(203, "Small APC", "PrototypeModule")]
    public void IndexContainsNamesAndModelTypes(int spriteId, string name, string type)
    {
        GameSpriteData sprite = CreateSprite(spriteId, GameSpriteFaction.Remnants, GameSpriteCategory.Other);
        var prototype = new GameSpritePrototypeAnimationSet(0, new GameSpriteDirectionalAnimationLayer(203, []));
        var data = new GameSpriteArchiveData([sprite], CreatePalettes(), [], [], [prototype]);
        WithDirectory(directory =>
        {
            Assert.Equal(1, UnitSpriteExporter.Export(data, directory));
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "index.json")));
            JsonElement root = document.RootElement;
            JsonElement entry = root.GetProperty("Sprites")[0];

            Assert.Equal(1, root.GetProperty("SpriteCount").GetInt32());
            Assert.Equal(1, root.GetProperty("FrameCount").GetInt32());
            Assert.Equal(name, entry.GetProperty("Name").GetString());
            Assert.Equal(type, entry.GetProperty("Type").GetString());
            Assert.Equal(3, entry.GetProperty("MaximumFrameWidth").GetInt32());
            Assert.Equal("Blue", entry.GetProperty("PlayerColorName").GetString());
            string metadataFile = entry.GetProperty("MetadataFile").GetString()!;
            Assert.DoesNotContain('\\', metadataFile);
            Assert.True(File.Exists(Path.Combine(directory, metadataFile)));
            Assert.NotEmpty(entry.GetProperty("Models").EnumerateArray());
        });
    }

    /// <summary>Describes body/head assembly, footprints, building states, and uncommon unit names.</summary>
    [Fact]
    public void CatalogPreservesModelingHints()
    {
        SpriteModelDescription head = Assert.Single(SpriteExportIndex.GetModels(218));
        Assert.Equal("Secondary", head.ComponentRole);
        Assert.Equal(217, head.PrimarySpriteId);
        Assert.Equal(218, head.SecondarySpriteId);
        JsonElement hints = JsonSerializer.SerializeToElement(head.ModelingHints);
        Assert.True(hints.GetProperty("Footprint").GetProperty("WidthInTiles").GetInt32() > 0);
        Assert.NotEmpty(hints.GetProperty("ConstructionAnimationIndices").EnumerateArray());

        SpriteModelDescription behind = Assert.Single(SpriteExportIndex.GetModels(164));
        Assert.True(behind.SecondarySpriteBehindPrimary);
        SpriteModelDescription bunker = Assert.Single(SpriteExportIndex.GetModels(258));
        Assert.Equal("Colossus", bunker.Name);
        Assert.Equal("Vehicle", bunker.Type);
        foreach (BuildingDefinition building in BuildingDefinitionCatalog.All)
        {
            Assert.Contains(SpriteExportIndex.GetModels(building.SpriteId), model => model.DefinitionId == building.Id);
        }
    }

    /// <summary>Indexes only the current export even when the destination contains unrelated files.</summary>
    [Fact]
    public void EmptyExportWritesEmptyIndex()
    {
        WithDirectory(directory =>
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "unrelated.txt"), "keep");
            Assert.Equal(0, UnitSpriteExporter.Export(CreateData([]), directory));
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "index.json")));
            Assert.Equal(0, document.RootElement.GetProperty("SpriteCount").GetInt32());
            Assert.Empty(document.RootElement.GetProperty("Sprites").EnumerateArray());
            Assert.Equal("keep", File.ReadAllText(Path.Combine(directory, "unrelated.txt")));
        });
    }

    /// <summary>Checks help, missing arguments, and invalid installations without exporting files.</summary>
    [Fact]
    public void CommandLineHandlesHelpAndInvalidArguments()
    {
        Assert.Equal(0, Program.Main(["--help"]));
        Assert.Equal(1, Program.Main([]));
        Assert.Equal(1, Program.Main(["only-one-directory"]));
        Assert.Equal(1, Program.Main([Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), "unused"]));
    }

    private static readonly uint[] TeamColors =
        [0xFF0000FF, 0xFFFF0000, 0xFFFFFF00, 0xFF008000, 0xFF00FF00, 0xFFFFFFFF, 0xFF808080, 0xFF800080];

    /// <summary>Builds one indexed frame with transparent, team-colored, and translucent pixels.</summary>
    private static GameSpriteData CreateSprite(
        int id,
        GameSpriteFaction faction,
        GameSpriteCategory category,
        bool useFactionPalettes = false)
    {
        IEnumerable<string> paletteIds = useFactionPalettes
            ? CreatePalettes().Select(palette => palette.Id)
            : Enumerable.Range(0, 8).Select(color => $"{faction}-{color}");
        var frame = new GameSpriteFrame(2, new Rectangle(0, 0, 3, 1), -7, 11, [],
            [new GameSpriteAttachmentPoint(0, 9, 4, 2)], GameSpritePaletteBinding.SpriteB, paletteIds);
        return new GameSpriteData(id, "test", category, faction,
            [new GameSpriteAnimation(3, 0, 256, -1, [frame])], [],
            new Dictionary<GameSpriteFrame, ReadOnlyMemory<byte>> { [frame] = new byte[] { 0, 1, 2 } });
    }

    /// <summary>Creates distinct palette identifiers for all three factions and eight colors.</summary>
    private static GameSpritePalette[] CreatePalettes()
    {
        var palettes = new List<GameSpritePalette>();
        foreach (GameSpriteFaction faction in new[]
            { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids })
        {
            for (int color = 0; color < TeamColors.Length; color++)
            {
                var colors = new uint[256];
                colors[1] = TeamColors[color];
                colors[2] = 0x80332211;
                palettes.Add(new GameSpritePalette($"{faction}-{color}", "test", faction, color, colors));
            }
        }

        return palettes.ToArray();
    }

    /// <summary>Creates an archive containing the supplied sprites and all synthetic palettes.</summary>
    private static GameSpriteArchiveData CreateData(GameSpriteData[] sprites) =>
        new(sprites, CreatePalettes(), [], [], []);

    /// <summary>Reads the encoded PNG dimensions, color type, and decompressed RGBA pixels.</summary>
    private static byte[] ReadPngPixels(string path)
    {
        byte[] png = File.ReadAllBytes(path);
        Assert.Equal(3, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(1, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        Assert.Equal(6, png[25]);

        using var compressed = new MemoryStream();
        for (int offset = 8; offset < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            if (png.AsSpan(offset + 4, 4).SequenceEqual("IDAT"u8))
            {
                compressed.Write(png.AsSpan(offset + 8, length));
            }

            offset += length + 12;
        }

        compressed.Position = 0;
        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        zlib.CopyTo(decoded);
        byte[] scanline = decoded.ToArray();
        Assert.Equal(0, scanline[0]);
        return scanline[1..];
    }

    /// <summary>Runs an export assertion in a fresh directory and removes its generated files.</summary>
    private static void WithDirectory(Action<string> action)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"cce-sprite-export-test-{Guid.NewGuid():N}");
        try
        {
            action(directory);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
