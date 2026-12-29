using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using System.Security.Cryptography;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Multiplayer.Lobby;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Binds both branches to one declared development scenario.</summary>
internal sealed record Experience(int Batch, string Controller, string Simulation, Trial Trial);

/// <summary>Maintains a resumable local archive with a deterministic, deduplicated training view.</summary>
internal static class ExperienceStore
{
    private static readonly string[] Kinds = ["attack", "defense", "ambush", "retreat", "oil", "stall", "air", "income", "mixed"];

    /// <summary>Reimports existing records and computes only missing cases.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--batch", "--bundle", "--seconds"], "--output");
        string path = options["--output"];
        Directory.CreateDirectory(path);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        var source = NeonModelBundle.LoadEmbedded();
        var candidate = options.TryGetValue("--bundle", out var file) ? NeonModelBundle.Load(file) : source;
        var builds = NeonLeague.Register(source, source, candidate);
        if (file != null) RegressionTrace.Run(path, limit.Token);
        DecisionTrials.VerifyFog(new("ambush", Factions[0], 99123, 120, 0), limit.Token);
        Collect(path, int.Parse(options.GetValueOrDefault("--batch", "0")), source.Id, Digest(builds),
            NeonPlayerAiFactory.FactoryId, limit.Token);
    }

    /// <summary>Assigns map families before generating any variants. Training and validation never use league maps.</summary>
    internal static CombatEpisode[] Schedule(int batch)
    {
        if (batch is < 0 or > 10000) throw new ArgumentOutOfRangeException(nameof(batch));
        return (from kind in Kinds from faction in Factions from family in new[] { 0, 1 }
            select new CombatEpisode(kind, faction, 100000 + batch * 100 + Array.IndexOf(Kinds, kind) * 6 +
                Array.IndexOf(Factions, faction) * 2 + family, 600, family)).ToArray();
    }

    /// <summary>Hashes the exact numeric representation without any locale-dependent formatting.</summary>
    internal static string Digest<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    /// <summary>Commits only complete records. An interrupted write never replaces a good file.</summary>
    internal static void Save<T>(string file, T value)
    {
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(value, TrainingJson.CompactStrictWithEnums));
        File.Move(file + ".tmp", file, true);
    }

    /// <summary>Reads strongly typed records, rejecting unknown fields.</summary>
    internal static T Read<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(file),
        TrainingJson.CompactStrictWithEnums) ?? throw new InvalidDataException("Empty record.");

    /// <summary>Uses the legal observation, excluding entity IDs, seeds and all outcome data.</summary>
    internal static string Key(Trial trial) => Digest(trial.Choices.Select(c => new { c.Action, c.X, c.Y, c.Features }));

    /// <summary>Reconstructs the index from source records. Validation positions take precedence on collisions.</summary>
    internal static Experience[] Load(string path)
    {
        var rows = Directory.GetFiles(path, "case-*.json").Order().Select(Read<Experience>).ToArray();
        foreach (var row in rows)
        {
            var t = row.Trial;
            if (!Schedule(row.Batch).Contains(t.Episode) || t.Reference.Length == 0 ||
                t.Preference != DecisionTrials.Preference(t.Reference, t.Changed) ||
                t.Choices.Length > 0 && (uint)t.Selected >= t.Choices.Length ||
                t.Changed.Length > 0 && (t.Alternative is not int i || i == t.Selected || (uint)i >= t.Choices.Length))
                throw new InvalidDataException("Invalid decision record.");
        }
        if (rows.Select(r => r.Simulation).Distinct().Count() > 1)
            throw new InvalidDataException("Mixed simulation builds.");
        return rows.OrderByDescending(r => r.Trial.Episode.MapFamily).ThenByDescending(r => r.Trial.Preference != 0)
            .DistinctBy(r => r.Trial.Choices.Length > 0 ? Key(r.Trial) : r.Trial.Episode.Seed.ToString()).ToArray();
    }

    /// <summary>Runs a short stratified batch and retains complete pairs even when the deadline expires.</summary>
    internal static void Collect(string path, int batch, string controller, string simulation, string actor, CancellationToken token)
    {
        var timer = Stopwatch.StartNew();
        var cases = Schedule(batch);
        int added = 0;
        try
        {
            Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token }, e =>
            {
                string file = Path.Combine(path, $"case-{e.Seed}.json");
                if (File.Exists(file))
                {
                    var old = Read<Experience>(file);
                    if (old.Controller != controller || old.Simulation != simulation || old.Trial.Episode != e)
                        throw new InvalidDataException("Checkpoint mismatch. Use a fresh directory.");
                    return;
                }
                int variation = batch + (e.Seed - e.MapFamily) / 2;
                var match = Start(e, fog: variation % 4 == 1 ? MultiplayerFogOfWarMode.LineOfSight :
                    MultiplayerFogOfWarMode.Off, resources: e.Kind == "income" ? 0 : variation % 2 == 0 ? 5000 : 22000, actor: actor);
                if (e.Kind == "oil")
                {
                    int extractor = GameEconomyDefinitions.Capture(e.Faction).Roles[BuildOrderRoles.OilExtractor];
                    match.State.Map.AddEntity(CompositionScenarioSetup.Building(extractor, 54, 40 + variation % 4, 8800, 2));
                }
                Advance(match, (e.Kind == "ambush" ? 160 : 20) + variation % 3 * 40, token);
                if (e.Kind == "ambush") CombatScenario.Reinforce(match, e, 10 + variation % 4 * 5);
                var trial = DecisionTrials.Compare(e, match, token, variation);
                Save(file, new Experience(batch, controller, simulation, trial));
                if (trial.Preference != 0) Interlocked.Increment(ref added);
            });
        }
        finally
        {
            var records = Load(path);
            var index = records.Select(r => new { r.Trial.Episode, r.Trial.Tick, Key = Key(r.Trial),
                Decision = r.Trial.Selected < 0 ? "missing" : r.Trial.Choices[r.Trial.Selected].Action.ToString(),
                Outcome = r.Trial.Alternative == null ? "missing" : r.Trial.Preference switch
                { > 0 => "reference", < 0 => "alternative", _ => "ambiguous" } }).ToArray();
            var missing = cases.Where(e => !File.Exists(Path.Combine(path, $"case-{e.Seed}.json"))).ToArray();
            Write(path, "index.json", new { batch, added, Seconds = timer.Elapsed.TotalSeconds,
                PairsPerMinute = added / timer.Elapsed.TotalMinutes, missing, index,
                Coverage = index.GroupBy(r => (r.Episode.Faction, r.Decision, r.Outcome))
                    .Select(g => new { g.Key.Faction, g.Key.Decision, g.Key.Outcome, Count = g.Count() }) });
            Console.WriteLine($"Indexed {records.Length} records, added {added} pairs, missing {missing.Length} cases.");
        }
    }
}
