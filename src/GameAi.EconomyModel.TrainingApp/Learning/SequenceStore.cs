using System.Diagnostics;
using GameAi.AiBotNeon.Models;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Checkpoints complete trees and keeps all branches of each parent in one partition.</summary>
internal static class SequenceStore
{
    /// <summary>Only missing trees are simulated on resume. The target count includes previously completed starts.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--count", "--seconds"], "--output");
        int count = int.Parse(options.GetValueOrDefault("--count", "180"));
        if (count is < 1 or > 100000) throw new ArgumentOutOfRangeException(nameof(count));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        var source = NeonModelBundle.LoadEmbedded();
        var identity = new EncounterStore.Identity(source.Id, NeonLeague.Register(source, source, source));
        string path = options["--output"];
        string manifest = Path.Combine(path, "sequences.json");
        if (!File.Exists(manifest))
        {
            ExperimentDirectory.Create(path);
            ExperienceStore.Save(manifest, identity);
        }
        else if (ExperienceStore.Digest(ExperienceStore.Read<EncounterStore.Identity>(manifest)) != ExperienceStore.Digest(identity))
            throw new InvalidDataException("Sequence build changed.");

        var timer = Stopwatch.StartNew();
        int added = 0;
        var workers = new ParallelOptions { CancellationToken = limit.Token, MaxDegreeOfParallelism = 4 };
        foreach (var batch in Enumerable.Range(0, count).Chunk(36))
        {
            Parallel.ForEach(batch, workers, i =>
            {
                string file = Path.Combine(path, $"tree-{i:D6}.json");
                if (File.Exists(file)) return;
                var tree = SequenceLab.Play(SequenceLab.Schedule(i), limit.Token);
                ExperienceStore.Save(file, tree);
                Interlocked.Increment(ref added);
            });
            Console.WriteLine($"Through {batch[^1] + 1}, added {added} in {timer.Elapsed.TotalSeconds:F1}s");
        }
        var pairs = Load(path, identity);
        Write(path, "coverage.json", new { count, added, Seconds = timer.Elapsed.TotalSeconds, Pairs = pairs.Length,
            Parents = pairs.DistinctBy(p => p.Setup.Match.Seed).Count(),
            Groups = pairs.GroupBy(p => (p.Setup.Match.Family, p.Setup.Match.Own)).Select(g =>
                new { g.Key.Family, g.Key.Own, Opening = g.Count(p => p.Opening), Follow = g.Count(p => !p.Opening) }) });
        Console.WriteLine($"Distinct sequence pairs: {pairs.Length}");
    }

    /// <summary>Allows a new optimizer build while requiring the same runtime, controllers and regenerated scenarios.</summary>
    internal static SequencePair[] Load(string path, EncounterStore.Identity current)
    {
        var stored = ExperienceStore.Read<EncounterStore.Identity>(Path.Combine(path, "sequences.json"));
        if (stored.Controller != current.Controller || current.Builds.Any(b => b.Key != nameof(NeonLeague) &&
            stored.Builds.GetValueOrDefault(b.Key) != b.Value))
            throw new InvalidDataException("Sequence simulation changed.");
        var pairs = new List<SequencePair>();
        foreach (string file in Directory.GetFiles(path, "tree-*.json").Order())
        {
            int index = int.Parse(Path.GetFileNameWithoutExtension(file)["tree-".Length..]);
            var tree = ExperienceStore.Read<SequenceTree>(file);
            if (tree.Setup != SequenceLab.Schedule(index)) throw new InvalidDataException("Sequence partition changed.");
            pairs.AddRange(SequenceLab.Pairs(tree));
        }
        return pairs.OrderByDescending(p => p.Setup.Match.Family)
            .DistinctBy(p => EncounterStore.Key(p.Choice.Original, p.Choice.Alternative)).ToArray();
    }
}
