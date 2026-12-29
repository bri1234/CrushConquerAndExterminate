using System.IO.Compression;
using GameCoreLib.Entity;
using GameMapGenerationLib.Terrain;
using GameCoreLib.Helper;
using GameCoreLib.LevelFiles;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

/// <summary>Builds the standalone arenas from geometry alone. Run from the repository root.</summary>
internal static class Program
{
    /// <summary>Authors each layout and writes it through the regular CCE serializer.</summary>
    private static void Main()
    {
        DeltaMaps.Build();
        DesertMaps.Build();
        CityMaps.Build();
        GrasslandMaps.Build();
        DryRiverMaps.Build();
    }

    /// <summary>Writes a reproducible map archive with its fallback terrain atlas.</summary>
    internal static void Save(string name, GameLevel level)
    {
        var map = level.Map;
        Console.WriteLine($"{name} {map.Entities.OfType<OilPatch>().Count()} wells, starts " +
            string.Join(" ", level.StartPositions.Select(p => $"{p.PosX / 32},{p.PosY / 32}")));
        var data = MapTerrainAtlas.Create(level);
        string path = Path.Combine("assets", "maps", "multiplayer", name + GameLevelFileFormat.FileExtension);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        GameLevelSaver.Save(path, data);

        // Keep rebuilds independent of the local clock.
        using var archive = ZipFile.Open(path, ZipArchiveMode.Update);
        foreach (ZipArchiveEntry entry in archive.Entries)
            entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }

    /// <summary>Places a neutral, optional technology objective with a deterministic identity.</summary>
    internal static void Bunker(GameMap map, int x, int y)
    {
        var bunker = new TechBunker(FixedVector2.FromPixels(x * 32, y * 32), 0, 18);
        bunker.RestorePersistentState(ImportedMapEntityId.Create("arena", "tech-bunker", x, y, 18));
        map.AddEntity(bunker);
    }
}
