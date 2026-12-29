using System.Security.Cryptography;
using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;
using GameRecordingLib;

namespace GameAi.EconomyModel.TrainingApp.FullGame;

/// <summary>Registers and evaluates the frozen prototype on a complete held-out matrix without selection.</summary>
internal static class ReleaseEvaluationCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.ReportsWithEnums;

    /// <summary>Enumerates two unseen connected-land maps, all factions, both starts and both visibility modes.</summary>
    internal static FullGameEpisode[] Episodes(int seed = 20830101, int firstFamily = 10) =>
        (from family in new[] { firstFamily, firstFamily + 1 }
         from faction in new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids }
         from swapped in new[] { false, true }
         from fog in new[] { false, true }
         from opponent in new[] { "passive", "argon" }
         select new FullGameEpisode(opponent, faction, seed++, family, swapped, fog)).ToArray();

    /// <summary>Replays a retained failed development case; it cannot replace an untouched final result.</summary>
    private static void Diagnose(string[] args, CancellationToken token)
    {
        if (args.Length != 4 || args[2] != "--output" || !int.TryParse(args[1], out int seed))
            throw new ArgumentException("release-diagnose DEVELOPMENT_SEED --output NEW_DIRECTORY");
        string output = args[3];
        ExperimentDirectory.Create(output, requireNew: true);
        var episode = Episodes(20800101, 4).Single(item => item.Seed == seed);
        var bundle = NeonModelBundle.LoadEmbedded();
        TrainingJson.Write(output, "registration.json", new { episode, bundle.Id, MaximumTicks = 60000 }, Json);
        var result = new FullGameScenario().Run(episode, new FullGameConfiguration { MaximumTicks = 60000, ContestTicks = 30000 },
            bundle, token, Path.Combine(output, "recording"));
        TrainingJson.Write(output, "report.json", result, Json);
        Console.WriteLine($"{seed}: {result.Outcome}; functional={result.Functional}; ticks={result.Match.CompletedTicks}");
        if (!result.Functional) throw new InvalidOperationException("Development regression failed.");
    }

    /// <summary>Writes registration before any match and preserves every result even when a functional gate fails.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        bool diagnose = args[0] == "release-diagnose";
        if (diagnose)
        {
            Diagnose(args, token);
            return;
        }
        bool profile = args[0] == "release-profile";
        bool selectedCase = profile && args.Length == 4;
        int optionIndex = selectedCase ? 2 : 1;
        if (args.Length != optionIndex + 2 || args[optionIndex] != "--output")
            throw new ArgumentException("release-evaluate --output NEW_DIRECTORY; release-profile [SEED] --output NEW_DIRECTORY");
        int? profileSeed = selectedCase ? int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : null;
        bool development = args[0] == "release-development";
        string output = args[optionIndex + 1];
        ExperimentDirectory.Create(output);
        var loadTimer = Stopwatch.StartNew();
        long loadAllocation = GC.GetAllocatedBytesForCurrentThread();
        var bundle = NeonModelBundle.LoadEmbedded();
        bundle.ValidateComplete();
        Write("model-preparation.json", new { Milliseconds = loadTimer.Elapsed.TotalMilliseconds, AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - loadAllocation });
        var config = new FullGameConfiguration { MaximumTicks = 60000, ContestTicks = 30000 };
        var episodes = profileSeed is { } seed ? [Episodes().Concat(Episodes(20820101, 8)).Concat(Episodes(20810101, 6)).Concat(Episodes(20800101, 4)).Single(episode => episode.Seed == seed)] :
            profile ? Episodes(20800101, 4).Where(episode => episode.Opponent == "argon" && episode.MapFamily == 4).ToArray() :
            development ? Episodes(20800101, 4) : Episodes();
        Write("registration.json", new { Scope = profile ? "RuntimeProfile" : development ? "DevelopmentMatrix" : "FinalMatrix", Bundle = bundle.Id, Episodes = episodes, Configuration = config,
            Workers = 1, Skill = "Normal", ProductionCostPercent = 100, ProductionTimePercent = 100,
            Runtime = Environment.Version.ToString(), Revision = RecordingRevision.TryDetect(),
            SteadyP99LimitMilliseconds = 20, SteadyMaximumLimitMilliseconds = 100, ArgonTimeoutRequiresIncomeAndArmy = true,
            Assemblies = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").Order().ToDictionary(path => Path.GetFileName(path)!,
                path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))) });
        var scenario = new FullGameScenario();
        var results = new List<FullGameResult>();
        var performance = new List<object>();
        bool costsAccepted = true;
        foreach (var episode in episodes)
        {
            using var observer = new ReleaseObserver(profile ? null : Path.Combine(output, "recordings", episode.Seed.ToString()));
            var result = scenario.Run(episode, config, bundle, token, observer: observer, captureDecisions: !profile, useDefaultFactory: true);
            if (episode.Opponent == "argon" && result.Outcome == FullGameOutcome.Timeout &&
                (result.Income is not > 0 || result.ProducedCombatUnits is not > 0))
                result = result with { Functional = false, Diagnostic = "Argon timeout without actual income and army production." };
            observer.Complete();
            costsAccepted &= observer.WithinLimits;
            results.Add(result);
            performance.Add(new { episode.Seed, Measurements = observer.Summary() });
            Write("report.json", results);
            Write("performance.json", performance);
            Console.WriteLine($"{episode.Seed} {episode.Faction}/{episode.Opponent} map={episode.MapFamily} swapped={episode.Swapped} fog={episode.Fog}: {result.Outcome}; functional={result.Functional}; ticks={result.Match.CompletedTicks}; rejections={result.Rejections}");
        }
        Write("summary.json", new { CostsAccepted = costsAccepted, Cases = results.Count, Functional = results.Count(result => result.Functional),
            Outcomes = results.GroupBy(result => result.Episode.Opponent).ToDictionary(group => group.Key,
                group => Enum.GetValues<FullGameOutcome>().ToDictionary(outcome => outcome.ToString(), outcome => group.Count(result => result.Outcome == outcome))) });
        if (results.Any(result => !result.Functional) || profile && !costsAccepted)
            throw new InvalidOperationException("Prototype release gate failed; keep the previous default and retained traces.");

        /// <summary>Stores raw evidence outside repository documentation.</summary>
        void Write(string name, object value) => TrainingJson.Write(output, name, value, Json);
    }
}
