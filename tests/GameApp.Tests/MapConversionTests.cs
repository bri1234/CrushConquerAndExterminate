using System.IO.Compression;
using System.Text.Json;
using GameApp.Assets;
using GameApp.Multiplayer;
using GameAssetConversionLib;
using GameAssetFormatsLib.MapdFormat;
using GameCoreLib.Entity;
using GameCoreLib.Helper;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Render;
using MapConverterApp;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies that layout conversion is independent of the original artwork.</summary>
public sealed class MapConversionTests
{
    /// <summary>A synthetic MAPD entry with no palette or tile images still provides terrain.</summary>
    [Fact]
    public void ReadsTerrainWithoutGraphics()
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        const int offset = 100;
        writer.Write(1);
        writer.Write(1);
        writer.Write(offset + 12);
        writer.Write(0x5343524C);
        writer.Write(32);
        writer.Write(32);
        writer.Write(2);
        writer.Write(1);
        writer.Write(64);
        writer.Write(32);
        writer.Write(offset + 44);
        writer.Write((byte)GameAssetFormatsLib.TerrainAttribute.Road);
        writer.Write((byte)GameAssetFormatsLib.TerrainAttribute.DeepWater);

        var layer = MapdFile.ReadTerrainLayer(buffer.ToArray(), offset);
        Assert.Equal(GameAssetFormatsLib.TerrainAttribute.Road, layer.TerrainAttributes.GetTerrainAttribute(0, 0));
        Assert.Equal(GameAssetFormatsLib.TerrainAttribute.DeepWater, layer.TerrainAttributes.GetTerrainAttribute(1, 0));
        Assert.Empty(layer.TileList);
        Assert.Empty(layer.TileMap);
    }

    /// <summary>Layouts use native terrain while older maps retain their own artwork.</summary>
    [Fact]
    public void LocalLayoutsUseCceTerrain()
    {
        var root = Directory.CreateTempSubdirectory("cce-layouts-");
        try
        {
            foreach (string folder in new[] { "layouts", "imported", "custom" })
            {
                var directory = root.CreateSubdirectory(folder);
                File.WriteAllBytes(Path.Combine(directory.FullName, folder + ".cce"), [1]);
            }

            var source = new LocalGameAssetSource(root.FullName, NullLogger.Instance);
            var maps = source.LoadData(CancellationToken.None, _ => { }).MultiplayerMaps;
            Assert.Equal(TerrainStyle.GreenDelta, maps.Single(map => map.Name == "LAYOUTS").DefaultStyle);
            Assert.Equal(TerrainStyle.MapArtwork, maps.Single(map => map.Name == "IMPORTED").DefaultStyle);
            Assert.Equal(TerrainStyle.MapArtwork, maps.Single(map => map.Name == "CUSTOM").DefaultStyle);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Runs the archive checks only when local source maps are explicitly available.</summary>
    private sealed class LocalMapsAttribute : FactAttribute
    {
        /// <summary>Skips installations without the optional integration-test data.</summary>
        public LocalMapsAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CCE_RENDER_TEST_INSTALLATION")))
                Skip = "Set CCE_RENDER_TEST_INSTALLATION to test local map conversion.";
        }
    }

    /// <summary>Checks every local multiplayer layout against its terrain, starts and neutral objects.</summary>
    [LocalMaps]
    public void MultiplayerLayoutsPreserveGameplayAndUseOnlyTheBundledAtlas()
    {
        var installation = Kknd2Installation.Resolve(Environment.GetEnvironmentVariable("CCE_RENDER_TEST_INSTALLATION")!);
        var root = Directory.CreateTempSubdirectory("cce-layout-check-");
        try
        {
            using var bundled = typeof(LocalGameAssetSource).Assembly.GetManifestResourceStream("Maps.TIDAL REACH.cce")!;
            using var reference = new ZipArchive(bundled);
            byte[] expected = ReadTileset(reference);
            foreach (string path in installation.MultiplayerLevelPaths)
            {
                MapConversion.Convert(path, root.FullName, CancellationToken.None);
                Assert.Throws<IOException>(() => MapConversion.Convert(path, root.FullName, CancellationToken.None));
                var source = ImportHelper.ImportKkndLayout(path);
                string name = "Layout_" + Path.GetFileNameWithoutExtension(path) + ".cce";
                string otherPlayer = root.CreateSubdirectory("second-player").FullName;
                MapConversion.Convert(path, otherPlayer, CancellationToken.None);
                using var first = File.OpenRead(Path.Combine(root.FullName, name));
                using var second = File.OpenRead(Path.Combine(otherPlayer, name));
                Assert.Equal(MultiplayerMapFingerprint.Compute(first), MultiplayerMapFingerprint.Compute(second));
                first.Position = 0;
                using var archive = new ZipArchive(first);
                Assert.Equal(3, archive.Entries.Count);
                Assert.Equal(expected, ReadTileset(archive));
                using var stream = archive.GetEntry("level.json")!.Open();
                var document = JsonSerializer.Deserialize<LevelDocument>(stream, GameLevelArchiveData.JsonOptions)!;
                var result = GameLevelArchiveData.CreateGameLevel(document, 7);
                Assert.Equal(source.StartPositions.Select(p => (p.PosX, p.PosY)),
                    result.StartPositions.Select(p => (p.PosX, p.PosY)));
                Assert.Equal(source.Map.Entities.Count, result.Map.Entities.Count);
                Assert.All(result.Map.Entities, entity => Assert.True(entity is OilPatch or TechBunker));
                Assert.Equal(source.Map.WidthInTiles, result.Map.WidthInTiles);
                Assert.Equal(source.Map.HeightInTiles, result.Map.HeightInTiles);
                for (int y = 0; y < result.Map.HeightInTiles; y++)
                for (int x = 0; x < result.Map.WidthInTiles; x++)
                {
                    Assert.Equal(source.Map.Tiles[x, y].Terrain, result.Map.Tiles[x, y].Terrain);
                    Assert.Null(result.Map.Tiles[x, y].OverlayTileId);
                }
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Checks that missions produce eight-player layouts or leave no output on rejection.</summary>
    [LocalMaps]
    public void MissionsBecomeSkirmishesOrAreSkipped()
    {
        var installation = Kknd2Installation.Resolve(Environment.GetEnvironmentVariable("CCE_RENDER_TEST_INSTALLATION")!);
        var root = Directory.CreateTempSubdirectory("cce-mission-check-");
        try
        {
            using var bundled = typeof(LocalGameAssetSource).Assembly.GetManifestResourceStream("Maps.TIDAL REACH.cce")!;
            using var reference = new ZipArchive(bundled);
            byte[] expected = ReadTileset(reference);
            foreach (string path in installation.SingleplayerLevelPaths)
            {
                string output = Path.Combine(root.FullName, "Layout_SP_" + Path.GetFileNameWithoutExtension(path) + ".cce");
                try
                {
                    MapConversion.Convert(path, root.FullName, CancellationToken.None);
                }
                catch (NotSupportedException ex)
                {
                    Assert.False(File.Exists(output));
                    Console.WriteLine($"Skipped {Path.GetFileName(path)} - {ex.Message}");
                    continue;
                }

                using var archive = ZipFile.OpenRead(output);
                Assert.Equal(expected, ReadTileset(archive));
                using var stream = archive.GetEntry("level.json")!.Open();
                var document = JsonSerializer.Deserialize<LevelDocument>(stream, GameLevelArchiveData.JsonOptions)!;
                var result = GameLevelArchiveData.CreateGameLevel(document, 7);
                Assert.Equal(8, result.StartPositions.Count);
                Assert.All(result.Map.Entities, entity => Assert.True(entity is OilPatch or TechBunker));
            }
            Console.WriteLine($"Saved {root.GetFiles("*.cce").Length} of {installation.SingleplayerLevelPaths.Count} missions.");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Reads the only artwork stored inside a CCE map archive.</summary>
    private static byte[] ReadTileset(ZipArchive archive)
    {
        using var stream = archive.GetEntry("tileset.png")!.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
