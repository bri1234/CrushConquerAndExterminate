using System.IO.Compression;
using System.Text.Json;
using GameAi.AiBotArgon;
using GameAi.AiBotHelium;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

if (args.Length < 4)
    throw new ArgumentException("Expected output-directory dev|reserve|normal seed workers [tick-limit] [case-index]");

PlayerAiCatalog.Register(new ArgonPlayerAiFactory());
PlayerAiCatalog.Register(new HeliumPlayerAiFactory());
Directory.CreateDirectory(args[0]);
int seed = int.Parse(args[2]);
int limit = args.Length > 4 ? int.Parse(args[4]) : 72000;
bool normal = args[1] == "normal";
MultiplayerAiSkill skill = normal ? MultiplayerAiSkill.Normal : MultiplayerAiSkill.Extreme;
(string Map, int First, int Second)[] arenas = args[1] switch
{
    "dev" => [("BRAIDED FORD", 0, 6), ("SCARAB PASS", 1, 5), ("IRON ORBIT", 0, 6),
        ("HIGH MEADOW", 1, 5), ("SALT FLATS", 3, 7)],
    "reserve" or "normal" => [("TIDAL REACH", 5, 7), ("RED FAULT", 0, 4), ("SWITCHYARD", 3, 5),
        ("THORN MAZE", 5, 6), ("LONG MARCH", 4, 6)],
    _ => throw new ArgumentException("Unknown map set")
};
GameSpriteFaction[] factions = [GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids];
var cases = Enumerable.Range(0, arenas.Length * 6).Where(i => !normal || i / 2 % 3 == i / 6 % 3);
if (args.Length > 5)
    cases = [int.Parse(args[5])];

Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = int.Parse(args[3]) }, index =>
{
    var (map, a, b) = arenas[index / 6];
    int pair = index / 2 % 3;
    if (index % 2 == 1) (a, b) = (b, a);
    string file = Path.Combine(args[0], $"{args[1]}-{seed}-{index:D2}.json");
    if (File.Exists(file)) return;

    GameLevel level = Load(map);
    var setup = new HeadlessMatchSetup(level, [
        new HeadlessPlayerSetup(1, factions[pair], 1, skill, new PlayerAiSelection("argon", "balanced")),
        new HeadlessPlayerSetup(2, factions[(pair + 1) % 3], 2, skill, new PlayerAiSelection("helium", null))])
    {
        MapName = map, RandomSeed = seed, Resources = 5000,
        StartPositionIndices = new Dictionary<int, int> { [1] = a, [2] = b },
        FogOfWarMode = normal ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off
    };

    var trace = new MatchTrace();
    HeadlessMatch match = HeadlessMatch.Create(setup, trace);
    for (int id = 1; id <= 2; id++)
    {
        var start = level.StartPositions[id == 1 ? a : b];
        if (match.StartPositions[id].PosX != start.PosX || match.StartPositions[id].PosY != start.PosY)
            throw new InvalidDataException("Mismatched start");
    }

    while (!match.IsComplete && match.CurrentTick < limit)
    {
        match.AdvanceTick();
    }

    var result = match.CreateResult();
    if (result.AiFailures.Count != 0 || result.DisabledPlayerIds.Count != 0)
        throw new InvalidOperationException(JsonSerializer.Serialize(result.AiFailures));

    File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new { index, limit, result, trace }));
    File.Move(file + ".tmp", file);
    Console.WriteLine($"{index:D2} {map} {result.WinningTeamId ?? 0} {result.CompletedTicks}");
});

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
