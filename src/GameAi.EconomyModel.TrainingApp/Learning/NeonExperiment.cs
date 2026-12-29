using System.Diagnostics;
using System.Security.Cryptography;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameAi.EconomyModel.Validation;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Runs bounded offline experiments against an immutable reference.</summary>
internal static class NeonExperiment
{
    internal static readonly GameSpriteFaction[] Factions =
        [GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids];

    /// <summary>Applies a wall clock limit even when a simulation stalls.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        string[] required = args[0] switch
        {
            "neon-continue" => ["--output", "--data", "--value"],
            "neon-value" => ["--output", "--data"],
            "neon-objectives" => ["--output", "--value"],
            _ => ["--output"]
        };
        string[] optional = args[0] switch
        {
            "neon-missions" => ["--kind"],
            "neon-continue" => ["--model", "--replay"],
            "neon-value" => ["--games"],
            _ => []
        };
        var options = TrainingArguments.Parse(args, [.. required, .. optional, "--seconds"], required);
        string output = options["--output"];
        int seconds = Seconds(options);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        ExperimentDirectory.Create(output);
        var reference = NeonModelBundle.LoadEmbedded();
        PlayerAiCatalog.Register(new NeonPlayerAiFactory(reference));
        var builds = new[] { typeof(HeadlessMatch), typeof(NeonPlayerAi), typeof(NeonExperiment) }
            .ToDictionary(type => type.Name, type => Hash(type.Assembly.Location));
        Write(output, "run.json", new { args, seconds, builds, reference.Id, GameRules.TicksPerSecond });
        switch (args[0])
        {
            case "neon-missions": MissionStudy.Run(output, options.GetValueOrDefault("--kind"), limit.Token); break;
            case "neon-specialists": SpecialistStudy.Run(output, limit.Token); break;
            case "neon-memory": MemoryStudy.Run(output, limit.Token); break;
            case "neon-collect": DecisionTrials.Collect(output, limit.Token); break;
            case "neon-value": ValueTraining.Run(output, options["--data"], options.GetValueOrDefault("--games"), limit.Token); break;
            case "neon-continue": CombatContinuation.Run(output, options, limit.Token); break;
            case "neon-objectives": ObjectiveTrials.Run(output, options["--value"], limit.Token); break;
            case "neon-benchmark": Benchmark(output, limit.Token); break;
            default: throw new ArgumentException("Unknown experiment.");
        }
    }

    /// <summary>Limits each command independently. A zero or invalid limit cannot disable the safety stop.</summary>
    internal static int Seconds(Dictionary<string, string> options) =>
        int.TryParse(options.GetValueOrDefault("--seconds", "120"), out int seconds) && seconds is > 0 and <= 86400
            ? seconds : throw new ArgumentException("Expected 1 to 86400 seconds.");

    /// <summary>Identifies the exact build or input used for an experiment.</summary>
    internal static string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));

    /// <summary>Writes human-readable evidence with named enums.</summary>
    internal static void Write<T>(string output, string name, T value) =>
        TrainingJson.Write(output, name, value, TrainingJson.ReportsWithEnums);

    /// <summary>Creates an ordinary Neon with the tactical fixture and a passive opposing base.</summary>
    internal static HeadlessMatch Start(CombatEpisode episode, IMatchObserver? trace = null,
        MultiplayerFogOfWarMode fog = MultiplayerFogOfWarMode.Off, int resources = 22000, string actor = NeonPlayerAiFactory.FactoryId)
    {
        var level = CombatScenario.CreateLevel(episode.Kind == "stall" ? episode with { Kind = "opening" } : episode);
        if (episode.Kind == "stall")
        {
            for (int x = 0; x < level.Map.WidthInTiles; x++)
                level.Map.Tiles[x, level.Map.HeightInTiles / 2].Terrain = TerrainAttribute.CliffSouth;
        }
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new(1, episode.Faction, 1, aiSelection: new(actor)), new(2, episode.Faction, 2)])
        {
            Resources = resources, RandomSeed = episode.Seed, FogOfWarMode = fog,
            StartingForce = episode.Kind == "opening" ? HeadlessStartingForce.Standard : HeadlessStartingForce.DeployedBase,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 }
        }, trace);
        foreach (var unit in level.Map.Entities.OfType<MobileEntity>())
            match.State.Map.AddEntity(CombatScenarioUnits.Create(unit.DefinitionId, unit.OwnerId, unit.Position, unit.Id));
        return match;
    }

    /// <summary>Advances to an absolute deadline, respecting terminal outcomes and cancellation.</summary>
    internal static void Advance(HeadlessMatch match, int until, CancellationToken token)
    {
        while (!match.IsComplete && match.CurrentTick < until)
        {
            token.ThrowIfCancellationRequested();
            match.AdvanceTick();
        }
    }

    /// <summary>Compares two restored suffixes with uninterrupted play, including command identity.</summary>
    private static void Benchmark(string output, CancellationToken token)
    {
        foreach (string kind in new[] { "ambush", "opening", "stall" })
        {
            int prefix = kind switch { "ambush" => 240, "opening" => 4800, _ => 7200 };
            var episode = new CombatEpisode(kind, GameSpriteFaction.Ashborn, 9123, prefix + 600, 0);
            var trace = new LearningTrace();
            var timer = Stopwatch.StartNew();
            var original = Start(episode, trace);
            Advance(original, prefix, token);
            if (kind == "ambush") CombatScenario.Reinforce(original, episode, 28);
            double prefixMs = timer.Elapsed.TotalMilliseconds;
            timer.Restart();
            var fork = original.CaptureFork();
            double captureMs = timer.Elapsed.TotalMilliseconds;
            var rows = new List<object>();
            (ulong, string)? expected = null;

            for (int i = 0; i < 3; i++)
            {
                timer.Restart();
                var match = i == 0 ? original : fork(trace);
                double restoreMs = timer.Elapsed.TotalMilliseconds;
                trace.Reset();
                long paths = AiSpatialQueries.PathSearches;
                timer.Restart();
                Advance(match, episode.MaximumTicks, token);
                double elapsed = timer.Elapsed.TotalSeconds;
                var result = match.CreateResult();
                var signature = (result.StateHash, trace.Digest());
                expected ??= signature;
                bool identical = signature == expected && result.AiFailures.Count == 0;
                int ticks = match.CurrentTick - prefix;
                rows.Add(new { prefixMs, captureMs, restoreMs, ticks, identical, result.StateHash,
                    Commands = signature.Item2, TicksPerSecond = ticks / elapsed,
                    SecondsPerMinute = elapsed * 60 * GameRules.TicksPerSecond / ticks,
                    DecisionP95Us = LearningTrace.P95(trace.Decisions.Select(d => d.ElapsedMicroseconds)),
                    Bytes = trace.Decisions.Sum(d => d.AllocatedBytes), Paths = AiSpatialQueries.PathSearches - paths });
                Write(output, kind + ".json", new { episode, rows });
                if (!identical) throw new InvalidDataException($"Replay diverged in {kind}.");
            }
        }
    }
}
