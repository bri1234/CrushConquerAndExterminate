using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Collects resumable encounter data independently of candidate selection or release games.</summary>
internal static class EncounterStore
{
    /// <summary>Identifies the frozen actor, engine and opponent builds used to generate this corpus.</summary>
    internal sealed record Identity(string Controller, Dictionary<string, string> Builds);

    /// <summary>Expands an existing corpus only when the original simulation setup still matches.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--count", "--seconds"], "--output");
        int count = int.Parse(options.GetValueOrDefault("--count", "180"));
        if (count is < 1 or > 100000) throw new ArgumentOutOfRangeException(nameof(count));
        string path = options["--output"];
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        var source = NeonModelBundle.LoadEmbedded();
        var identity = new Identity(source.Id, NeonLeague.Register(source, source, source));
        Directory.CreateDirectory(path);
        string manifest = Path.Combine(path, "encounters.json");
        if (File.Exists(manifest))
        {
            if (ExperienceStore.Digest(ExperienceStore.Read<Identity>(manifest)) != ExperienceStore.Digest(identity))
                throw new InvalidDataException("Encounter build changed. Use a fresh directory.");
        }
        else
        {
            if (Directory.EnumerateFileSystemEntries(path).Any()) throw new InvalidDataException("Unrelated output directory.");
            ExperienceStore.Save(manifest, identity);
        }
        var timer = Stopwatch.StartNew();
        var workers = new ParallelOptions { CancellationToken = limit.Token, MaxDegreeOfParallelism = 4 };
        int added = 0, pairs = 0;
        try
        {
            foreach (var batch in Enumerable.Range(0, count).Chunk(36))
            {
                Parallel.ForEach(batch, workers, i =>
                {
                    string file = Path.Combine(path, $"encounter-{i:D6}.json");
                    if (File.Exists(file)) return;
                    var result = EncounterLab.Play(EncounterLab.Schedule(i), limit.Token);
                    ExperienceStore.Save(file, result);
                    Interlocked.Increment(ref added);
                    Interlocked.Add(ref pairs, EncounterLab.Pairs(result, source.Id, "").Count());
                });
                Console.WriteLine($"Through {batch[^1] + 1}: {added} new encounters, {pairs} useful branches, {timer.Elapsed.TotalSeconds:F1}s");
            }
        }
        finally
        {
            var data = Load(path, identity);
            Write(path, "coverage.json", new { count, added, pairs, Seconds = timer.Elapsed.TotalSeconds,
                Records = Directory.GetFiles(path, "encounter-*.json").Length, Distinct = data.Length,
                Training = data.Count(e => e.Trial.Episode.MapFamily == 0), Validation = data.Count(e => e.Trial.Episode.MapFamily == 1),
                Groups = data.GroupBy(x => (x.Trial.Episode.Faction, x.Trial.Episode.Kind, x.Trial.Episode.MapFamily))
                    .Select(g => new { g.Key.Faction, Opponent = g.Key.Kind, Family = g.Key.MapFamily, Count = g.Count() }) });
            Console.WriteLine($"Distinct usable comparisons: {data.Length}");
        }
    }

    /// <summary>Separates roles before fitting and removes identical or reversed feature pairs across all encounters.</summary>
    internal static Experience[] Load(string path, Identity identity)
    {
        string simulation = ExperienceStore.Digest(identity);
        var data = new List<Experience>();
        foreach (string file in Directory.GetFiles(path, "encounter-*.json").Order())
        {
            var record = ExperienceStore.Read<EncounterResult>(file);
            int i = int.Parse(Path.GetFileNameWithoutExtension(file)["encounter-".Length..]);
            if (record.Setup != EncounterLab.Schedule(i)) throw new InvalidDataException("Unexpected scenario or partition.");
            data.AddRange(EncounterLab.Pairs(record, identity.Controller, simulation));
        }
        return data.OrderByDescending(row => row.Trial.Episode.MapFamily).DistinctBy(row => Key(row.Trial)).ToArray();
    }

    /// <summary>Excludes IDs, absolute positions and outcomes from the model input fingerprint.</summary>
    internal static string Key(Trial trial) => Key(trial.Choices[trial.Selected], trial.Choices[trial.Alternative!.Value]);

    /// <summary>Both orders of a comparison share one fingerprint across all collection methods.</summary>
    internal static string Key(Option first, Option second)
    {
        string a = ExperienceStore.Digest(first.Features);
        string b = ExperienceStore.Digest(second.Features);
        return string.CompareOrdinal(a, b) < 0 ? a + b : b + a;
    }
}
