using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Runs a deterministic development loop. No path in this loop writes deployed resources.</summary>
internal static class Generation
{
    /// <summary>Build and parent identity are checked before any previously completed work can be consumed.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--seconds", "--generations", "--pause-after", "--previous", "--encounters"], "--output");
        string root = options["--output"];
        int count = int.Parse(options.GetValueOrDefault("--generations", "1"));
        int pause = int.Parse(options.GetValueOrDefault("--pause-after", "20"));
        if (count is < 1 or > 100 || pause is < 1 or > 20) throw new ArgumentOutOfRangeException(nameof(args));
        var timer = Stopwatch.StartNew();
        int seconds = Seconds(options);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        var parent = NeonModelBundle.LoadEmbedded();
        var previous = options.TryGetValue("--previous", out var file) ? NeonModelBundle.Load(file) : parent;
        var builds = NeonLeague.Register(parent, previous, parent);
        string simulation = ExperienceStore.Digest(builds);
        string actor = NeonPlayerAiFactory.FactoryId;
        Directory.CreateDirectory(root);
        var history = new List<Experience>();
        if (options.TryGetValue("--encounters", out var encounters))
            history.AddRange(EncounterStudy.Import(encounters, parent.Id, builds));
        string? corpus = history.Count == 0 ? null : ExperienceStore.Digest(history);
        for (int generation = 0; generation < count; generation++)
        {
            string path = Path.Combine(root, $"generation-{generation}");
            Directory.CreateDirectory(path);
            string store = Path.Combine(path, "store");
            Directory.CreateDirectory(store);
            string verdict = Path.Combine(path, "decision.json");
            bool alreadyScreened = File.Exists(verdict);
            var schedule = LeagueExperience.Schedule(generation);
            string identity = ExperienceStore.Digest(new { Parent = parent.Id, Previous = previous.Id, builds, schedule, corpus });
            string stamp = Path.Combine(path, "identity.json");
            if (File.Exists(stamp) && ExperienceStore.Read<string>(stamp) != identity)
                throw new InvalidDataException("Generation identity changed. Choose a new directory.");
            ExperienceStore.Save(stamp, identity);
            string snapshot = Path.Combine(path, "parent");
            Directory.CreateDirectory(snapshot);
            CombatContinuation.Save(snapshot, parent, parent.CombatModel!);
            Write(path, "settings.json", new { builds, Parent = parent.Id, Previous = previous.Id, schedule, corpus });
            Checkpoint("collection");
            ExperienceStore.Collect(store, generation, parent.Id, simulation, actor, limit.Token);
            var workers = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = limit.Token };
            Parallel.ForEach(schedule, workers, item =>
            {
                string sample = Path.Combine(path, $"play-{item.Seed}.json");
                if (!File.Exists(sample))
                    ExperienceStore.Save(sample, LeagueExperience.Play(item, actor, parent.Id, simulation, generation, limit.Token));
            });
            history.AddRange(ExperienceStore.Load(store));
            foreach (var item in schedule)
            {
                var sample = ExperienceStore.Read<Experience>(Path.Combine(path, $"play-{item.Seed}.json"));
                if (sample.Controller != parent.Id || sample.Simulation != simulation || sample.Trial.Episode.Seed != item.Seed ||
                    sample.Trial.Episode.MapFamily != 0 || sample.Trial.Preference != DecisionTrials.Preference(sample.Trial.Reference, sample.Trial.Changed))
                    throw new InvalidDataException("Different self-play record.");
                history.Add(sample);
            }
            var data = history.Where(r => r.Trial.Preference != 0).OrderByDescending(r => r.Trial.Episode.MapFamily)
                .DistinctBy(r => corpus == null ? ExperienceStore.Key(r.Trial) : EncounterStore.Key(r.Trial)).ToArray();
            string dataset = ExperienceStore.Digest(data);
            Checkpoint("fit", dataset);
            string selected = Path.Combine(path, "selection.json");
            var fit = File.Exists(selected) ? ExperienceStore.Read<Selection>(selected)
                : CombatStudy.Fit(path, data, parent, null, limit.Token);
            if (fit.Data != dataset) throw new InvalidDataException("Dataset changed after fitting.");
            var model = NeonModelBundle.Load(Path.Combine(path, "bundle.json"));
            var optimizer = Path.Combine(path, fit.Name + ".adam.json");
            string state = File.Exists(optimizer) ? Hash(optimizer) : "output-only SGD";
            if (!model.CombatModel!.CopyWeights().SequenceEqual(NeuralCombatModel.Load(Path.Combine(path, fit.Name + ".json")).CopyWeights()))
                throw new InvalidDataException("Selection and model disagree.");
            string candidate = $"challenger-{generation}";
            PlayerAiCatalog.Register(new LeagueBot(candidate, model));
            var cases = NeonLeague.Schedule("screen");
            var blocks = new List<LeagueBlock>();
            Checkpoint("screen", dataset, state, model.Id);
            foreach (var batch in cases.Take(pause).Chunk(4))
            {
                if (timer.Elapsed.TotalSeconds >= seconds - 1) return;
                Parallel.ForEach(batch, workers, item =>
                {
                    string record = Path.Combine(path, $"block-{item.Seed}.json");
                    if (File.Exists(record)) return;
                    var games = new List<LeagueGame>();
                    foreach (bool swapped in new[] { false, true })
                        foreach (bool challenger in new[] { swapped, !swapped })
                            games.Add(NeonLeague.Play(item, swapped, challenger, "screen", limit.Token,
                                challenger ? candidate : actor));
                    ExperienceStore.Save(record, new LeagueBlock(item, games.ToArray()));
                });
                foreach (var item in batch)
                {
                    var block = ExperienceStore.Read<LeagueBlock>(Path.Combine(path, $"block-{item.Seed}.json"));
                    LeagueReport.Validate(item, block);
                    blocks.Add(block);
                }
                Checkpoint("screen", dataset, state, model.Id, blocks.Count);
            }
            if (blocks.Count < cases.Length) return;
            var differences = blocks.Select(LeagueReport.Delta).ToArray();
            var interval = LeagueReport.Interval(differences);
            var reasons = Reasons(fit, blocks);
            if (reasons.Length == 0)
            {
                Checkpoint("tactical", dataset, state, model.Id, blocks.Count);
                CombatContinuation.Replay(path, parent, model.CombatModel!, limit.Token);
                if (CriticalRegression(path)) reasons = ["critical tactical regression"];
            }
            var ledger = blocks.Select(b => new { b.Case, Games = b.Games.Select(g => g with { Times = [] }) }).ToArray();
            ExperienceStore.Save(Path.Combine(path, "ledger.json"), ledger);
            var decision = new { Parent = parent.Id, Candidate = model.Id, Champion = reasons.Length == 0 ? model.Id : parent.Id,
                Delta = differences.Average(), interval.Low, interval.High, reasons, Ledger = ExperienceStore.Digest(ledger) };
            if (alreadyScreened && File.ReadAllText(verdict) != JsonSerializer.Serialize(decision, TrainingJson.CompactStrictWithEnums))
                throw new InvalidDataException("Completed generation no longer matches its frozen decision.");
            ExperienceStore.Save(verdict, decision);
            Checkpoint("complete", dataset, state, model.Id, blocks.Count);
            Console.WriteLine(JsonSerializer.Serialize(decision));
            if (reasons.Length > 0)
            {
                // A new rejection ends this invocation. An explicit extension may add data to the same parent.
                if (!alreadyScreened) return;
                continue;
            }
            parent = model;
            actor = candidate;

            /// <summary>Random streams restart from immutable case and epoch seeds. No partial optimizer update is consumed.</summary>
            void Checkpoint(string stage, string? dataset = null, string? optimizer = null, string? model = null, int complete = 0)
            {
                ExperienceStore.Save(Path.Combine(path, "checkpoint.json"), new { stage, generation, identity, dataset,
                    Parent = parent.Id, model, optimizer, complete, RandomSeeds = schedule.Select(c => c.Seed),
                    FitSeeds = new[] { 121315, 121316, 121317 }, RemainingSeconds = Math.Max(0, seconds - timer.Elapsed.TotalSeconds) });
            }
        }
    }

    /// <summary>Requires every established exercise success to survive before advancing the training parent.</summary>
    internal static bool CriticalRegression(string path)
    {
        var references = Directory.GetFiles(path, "reference-*.json");
        if (references.Length != 16) return true;
        foreach (var file in references)
        {
            string candidate = Path.Combine(path, Path.GetFileName(file).Replace("reference-", "candidate-"));
            if (!File.Exists(candidate)) return true;
            using var before = JsonDocument.Parse(File.ReadAllText(file));
            using var after = JsonDocument.Parse(File.ReadAllText(candidate));
            if (after.RootElement.GetProperty("AiFailures").GetArrayLength() > 0 ||
                after.RootElement.GetProperty("RejectedCommands").GetInt32() > 0 ||
                before.RootElement.GetProperty("Passed").GetBoolean() && !after.RootElement.GetProperty("Passed").GetBoolean())
                return true;
        }
        return false;
    }

    /// <summary>Rejects weak or inconclusive screens. A training champion still requires independent qualification.</summary>
    internal static string[] Reasons(Selection fit, List<LeagueBlock> blocks)
    {
        var reasons = new List<string>();
        if (fit.Loss >= fit.ReferenceLoss || fit.Correct < fit.ReferenceCorrect) reasons.Add("validation");
        if (blocks.Count != 20 || LeagueReport.Interval(blocks.Select(LeagueReport.Delta).ToArray()).Low <= 0)
            reasons.Add("inconclusive or negative paired screen");
        if (blocks.Any(b => b.Games.Any(g => g.Failures > 0 || g.Illegal > 0 || g.Conflict))) reasons.Add("unsafe orders");
        if (blocks.GroupBy(b => b.Case.Own).Any(g => g.Average(LeagueReport.Delta) < -.05)) reasons.Add("faction regression");
        if (blocks.Any(b => b.Case.Seed is 41009 or 41017 && LeagueReport.Delta(b) < 0)) reasons.Add("known regression");
        return reasons.ToArray();
    }
}
