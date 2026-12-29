using GameApp.Application;
using GameApp.Audio;
using GameApp.Multiplayer;
using GameApp.Networking;
using GameCoreLib.Helper;
using GameCoreLib.LevelFiles;
using GameCoreLib.Render;
using Microsoft.Extensions.Logging;

namespace GameApp.Assets;

/// <summary>Always starts with the embedded arenas, then adds local maps from the user directory.</summary>
internal sealed class LocalGameAssetSource(string mapsDirectory, ILogger logger)
{
    /// <summary>Gets the per-user map directory alongside the game settings.</summary>
    internal static string UserMaps => GameSettingsStore.GetDefaultFilePath("maps");

    /// <summary>Loads the authored arenas first so optional files cannot replace them.</summary>
    internal GameAssetData LoadData(CancellationToken cancellationToken, Action<GameAssetLoadProgress> reportProgress)
    {
        var maps = new List<MultiplayerMapArchive>
        {
            Bundled("TIDAL REACH", TerrainStyle.GreenDelta),
            Bundled("SUNDER RIDGE", TerrainStyle.OchreDesert),
            Bundled("IRON ORBIT", TerrainStyle.RuinedCity),
            Bundled("PINE HOLLOW", TerrainStyle.OliveGrassland),
            Bundled("SALT FLATS", TerrainStyle.DryRiver),
            Bundled("BRAIDED FORD", TerrainStyle.GreenDelta),
            Bundled("MANGROVE KEYS", TerrainStyle.GreenDelta),
            Bundled("FLOODGATE", TerrainStyle.GreenDelta),
            Bundled("SCARAB PASS", TerrainStyle.OchreDesert),
            Bundled("BROKEN CROWN", TerrainStyle.OchreDesert),
            Bundled("RED FAULT", TerrainStyle.OchreDesert),
            Bundled("SWITCHYARD", TerrainStyle.RuinedCity),
            Bundled("LOCK NINE", TerrainStyle.RuinedCity),
            Bundled("BLACK SITE", TerrainStyle.RuinedCity),
            Bundled("TWIN LAKES", TerrainStyle.OliveGrassland),
            Bundled("HIGH MEADOW", TerrainStyle.OliveGrassland),
            Bundled("THORN MAZE", TerrainStyle.OliveGrassland),
            Bundled("DUST DEVIL", TerrainStyle.DryRiver),
            Bundled("LOST OASIS", TerrainStyle.DryRiver),
            Bundled("LONG MARCH", TerrainStyle.DryRiver),
            Bundled("REED SOUND", TerrainStyle.GreenDelta),
            Bundled("SPLIT CURRENT", TerrainStyle.GreenDelta),
            Bundled("COPPER SHELF", TerrainStyle.OchreDesert),
            Bundled("NEEDLE GAP", TerrainStyle.OchreDesert),
            Bundled("EAST WHARF", TerrainStyle.RuinedCity),
            Bundled("OLD FOUNDRY", TerrainStyle.RuinedCity),
            Bundled("FERN VALE", TerrainStyle.OliveGrassland),
            Bundled("MOORLAND", TerrainStyle.OliveGrassland),
            Bundled("WADI RUN", TerrainStyle.DryRiver),
            Bundled("AMBER BASIN", TerrainStyle.DryRiver),
        };
        reportProgress(new GameAssetLoadProgress(1, 3));
        var names = maps.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        LoadLocalMaps(Path.Combine(mapsDirectory, GameStorage.GameUserPaths.LayoutsDirectory),
            maps, names, cancellationToken, TerrainStyle.GreenDelta);
        LoadLocalMaps(Path.Combine(mapsDirectory, "imported"), maps, names, cancellationToken);
        LoadLocalMaps(Path.Combine(mapsDirectory, "custom"), maps, names, cancellationToken);
        if (GameAssetLocator.FindDirectory("multiplayer") is string legacy)
            LoadLocalMaps(legacy, maps, names, cancellationToken);

        reportProgress(new GameAssetLoadProgress(2, 3));
        var sounds = GameSoundArchive.Load();
        reportProgress(new GameAssetLoadProgress(3, 3));
        return new GameAssetData(mapsDirectory, sounds, maps.AsReadOnly());
    }

    /// <summary>Reads one explicitly named project resource from the game assembly.</summary>
    private static MultiplayerMapArchive Bundled(string name, TerrainStyle style)
    {
        string resourceName = $"Maps.{name}{GameLevelFileFormat.FileExtension}";
        using Stream stream = typeof(LocalGameAssetSource).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException($"Missing bundled map {name}.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return new MultiplayerMapArchive(name, buffer.ToArray()) { DefaultStyle = style };
    }

    /// <summary>Ignores missing directories, unreadable maps and duplicate lobby names.</summary>
    private void LoadLocalMaps(string directory, List<MultiplayerMapArchive> maps,
        HashSet<string> names, CancellationToken cancellationToken, TerrainStyle style = TerrainStyle.MapArtwork)
    {
        if (!Directory.Exists(directory)) return;
        try
        {
            var files = Directory.EnumerateFiles(directory)
                .Where(path => Path.GetExtension(path).Equals(GameLevelFileFormat.FileExtension, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string name = Path.GetFileNameWithoutExtension(file);
                if (maps.Count >= LockstepNetworkProtocol.MaximumMapCount) break;
                if (string.IsNullOrWhiteSpace(name) || name.Length > LockstepNetworkProtocol.MaximumMapNameLength ||
                    names.Contains(name))
                {
                    logger.LogWarning("Skipping unavailable or duplicate map name {Map}", file);
                    continue;
                }

                try
                {
                    maps.Add(new MultiplayerMapArchive(name, File.ReadAllBytes(file), isLocal: true) { DefaultStyle = style });
                    names.Add(name);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    logger.LogWarning(exception, "Skipping unreadable map {Map}", file);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not read optional map directory {Directory}", directory);
        }
    }
}
