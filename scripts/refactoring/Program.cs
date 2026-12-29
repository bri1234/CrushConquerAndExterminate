using System.IO.Compression;
using System.Text.Json;
using GameAi.AiBotArgon;
using GameAi.AiBotNeon;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

using GameCoreLib.Multiplayer;

if (args.Length != 1)
    throw new ArgumentException("Expected a trace output directory.");

PlayerAiCatalog.Register(new ArgonPlayerAiFactory());
PlayerAiCatalog.Register(new NeonPlayerAiFactory(null));
Directory.CreateDirectory(args[0]);

Run("TIDAL REACH", GameSpriteFaction.Remnants, false);
Run("BRAIDED FORD", GameSpriteFaction.Mechanoids, false);
Run("BRAIDED FORD", GameSpriteFaction.Mechanoids, true);

/// <summary>Records the same starting positions, commands and state samples for each revision.</summary>
void Run(string map, GameSpriteFaction faction, bool resume)
{
    var setup = new HeadlessMatchSetup(Load(map), [
        new HeadlessPlayerSetup(1, faction, 1, MultiplayerAiSkill.Normal, new PlayerAiSelection("argon", "balanced")),
        new HeadlessPlayerSetup(2, GameSpriteFaction.Ashborn, 2, MultiplayerAiSkill.Normal, new PlayerAiSelection("neon", null))])
    {
        MapName = map,
        RandomSeed = 42,
        Resources = 5000,
        StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        FogOfWarMode = MultiplayerFogOfWarMode.LineOfSight,
        ResumeTicks = resume ? [3000] : [],
    };

    string name = map + (resume ? "-resume" : "") + ".txt";
    using var output = new StreamWriter(Path.Combine(args[0], name));
    var match = HeadlessMatch.Create(setup, new Trace(output));
    while (!match.IsComplete && match.CurrentTick < 12000)
    {
        match.AdvanceTick();
    }

    var result = match.CreateResult();
    if (result.AiFailures.Count != 0 || result.DisabledPlayerIds.Count != 0)
        throw new InvalidOperationException(JsonSerializer.Serialize(result.AiFailures));

    output.WriteLine($"{match.CurrentTick} {result.WinningTeamId} {GameStateHasher.Compute(match.State)}");
    Console.WriteLine(name);
}

/// <summary>Reads the bundled CCE through the same level decoder as the client, without a graphics device.</summary>
static GameLevel Load(string map)
{
    using var zip = ZipFile.OpenRead(Path.Combine("assets", "maps", "multiplayer", map + GameLevelFileFormat.FileExtension));
    using var manifest = zip.GetEntry("manifest.json")!.Open();
    using var data = zip.GetEntry("level.json")!.Open();
    var options = GameLevelArchiveData.JsonOptions;
    var info = JsonSerializer.Deserialize<ManifestDocument>(manifest, options)!;
    var level = JsonSerializer.Deserialize<LevelDocument>(data, options)!;
    return GameLevelArchiveData.CreateGameLevel(level,
        info.TilesetWidth / info.TileWidth * (info.TilesetHeight / info.TileHeight));
}

/// <summary>Observes the authoritative command list used by the headless simulation.</summary>
internal sealed class Trace(TextWriter output) : IMatchObserver
{
    /// <inheritdoc/>
    public void OnStarted(HeadlessMatch match) => Sample(match);

    /// <inheritdoc/>
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
    {
        foreach (GameCommand command in commands)
        {
            output.WriteLine($"{match.CurrentTick} {JsonSerializer.Serialize(command)}");
        }

        if (match.CurrentTick % 200 == 0)
            Sample(match);
    }

    /// <summary>Writes a deterministic checkpoint.</summary>
    private void Sample(HeadlessMatch match) =>
        output.WriteLine($"{match.CurrentTick} {GameStateHasher.Compute(match.State)}");
}
