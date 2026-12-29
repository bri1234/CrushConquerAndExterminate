using GameCoreLib.Helper;
using GameCoreLib.LevelFiles;
using GameMapGenerationLib.Conversion;
using GameMapGenerationLib.Terrain;

namespace MapConverterApp;

/// <summary>Converts one local map into a skirmish layout with CCE terrain.</summary>
public static class MapConversion
{
    /// <summary>Distinguishes mission layouts from multiplayer maps and older full-art imports.</summary>
    internal static string OutputName(string path)
    {
        string prefix = IsMission(path) ? "Layout_SP_" : "Layout_";
        return prefix + Path.GetFileNameWithoutExtension(path) + GameLevelFileFormat.FileExtension;
    }

    /// <summary>Writes a new map only after a complete playable layout is available.</summary>
    public static void Convert(string path, string destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string output = Path.Combine(destination, OutputName(path));
        if (File.Exists(output))
            throw new IOException("Already converted. The existing file was kept.");

        var level = ImportHelper.ImportKkndLayout(path);
        ImportedGameLevelData data = MapTerrainAtlas.Create(level);
        if (IsMission(path))
        {
            if (!SingleplayerMultiplayerMapConverter.TryConvert(data, Path.GetFileNameWithoutExtension(path),
                    out var converted, out string reason, token))
                throw new NotSupportedException(reason.Split(';', 2)[0]);

            data = converted;
        }

        if (data.Level.StartPositions.Count < 2)
            throw new InvalidDataException("This layout has fewer than two starts.");

        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(destination);
        GameLevelSaver.Save(output, data, overwrite: false);
    }

    /// <summary>Returns whether the file requires new multiplayer start positions.</summary>
    private static bool IsMission(string path) =>
        string.Equals(Path.GetExtension(path), ".lps", StringComparison.OrdinalIgnoreCase);
}
