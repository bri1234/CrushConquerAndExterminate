using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameCoreLib.Ai;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Development games with ordinary bases, oil, production and a frozen opponent on both sides.</summary>
internal static class FieldStudy
{
    /// <summary>Generates a balanced nine-block round independent of both release suites.</summary>
    internal static LeagueCase[] Schedule() => Enumerable.Range(0, 9).Select(i =>
        new LeagueCase(8100000 + i, Factions[i % 3], Factions[i / 3],
            new[] { "argon", "helium", "previous" }[(i + i / 3) % 3],
            0, false, i % 2 == 0, 5, 12000, 24000, false)).ToArray();

    /// <summary>Records per-side results independently so an interrupted job only loses unfinished games.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--bundle", "--seconds"], "--output");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        string path = options["--output"];
        var source = NeonModelBundle.LoadEmbedded();
        bool candidate = options.TryGetValue("--bundle", out var file);
        var model = file == null ? source : NeonModelBundle.Load(file);
        model.ValidateComplete();
        var builds = NeonLeague.Register(source, source, model);
        var cases = Schedule();
        string identity = ExperienceStore.Digest(new { builds, cases, source.Id, Actor = model.Id, candidate });
        Directory.CreateDirectory(path);
        string manifest = Path.Combine(path, "identity.json");
        if (File.Exists(manifest))
        {
            if (ExperienceStore.Read<string>(manifest) != identity) throw new InvalidDataException("Field study changed.");
        }
        else
        {
            if (Directory.EnumerateFileSystemEntries(path).Any()) throw new InvalidDataException("Unrelated directory.");
            ExperienceStore.Save(manifest, identity);
            Write(path, "inputs.json", new { builds, cases, source.Id, Actor = model.Id, candidate });
        }

        var jobs = from swapped in new[] { false, true } from item in cases select (item, swapped);
        Parallel.ForEach(jobs.ToArray(), new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = limit.Token }, job =>
        {
            var (item, swapped) = job;
            string result = Path.Combine(path, $"game-{item.Seed}-{swapped}.json");
            if (File.Exists(result)) return;
            var trace = new LeagueObserver();
            var match = NeonLeague.Create(item, swapped, candidate ? "current" : NeonPlayerAiFactory.FactoryId, trace);
            var manager = DecisionTrials.Manager<CombatManager>(match);
            var counts = new Dictionary<CombatAction, int>();
            manager.DecisionObserver = (menu, index) =>
            {
                var action = menu[index].Action;
                counts[action] = counts.GetValueOrDefault(action) + 1;
            };
            for (int tick = 4000; tick <= item.Ticks && !match.IsComplete; tick += 4000)
            {
                Advance(match, tick, limit.Token);
                var state = match.CreateResult();
                Console.WriteLine($"{item.Seed} {swapped} {state.CompletedTicks} {trace.Damage} {state.WinningTeamId}");
                Write(path, $"snapshot-{item.Seed}-{swapped}-{tick}.json", new { state.Players, counts, trace.Damage,
                    trace.Illegal, trace.Conflict, trace.Violation, manager.StalledTargets, trace.Strategies });
            }
            var end = match.CreateResult();
            double? score = !match.IsComplete ? null : end.WinningTeamId switch { 1 => 1, 2 => 0, _ => .5 };
            var game = new LeagueGame(candidate, swapped, score, match.CurrentTick, end.StateHash, trace.Damage, trace.LastDamage,
                end.AiFailures.Count, trace.Illegal, trace.Conflict, trace.Times.ToArray(), trace.Strategies.Order().ToArray());
            ExperienceStore.Save(result, game);
        });
    }

    /// <summary>Pairs completed ordinary games only when build, reference, settings and starting sides match.</summary>
    internal static void Report(string[] args)
    {
        var options = TrainingArguments.Parse(args, ["--reference", "--data", "--output"], "--reference", "--data", "--output");
        string path = options["--output"];
        var reference = Load(options["--reference"], false);
        var candidate = Load(options["--data"], true);
        if (reference.Id != candidate.Id || !reference.builds.OrderBy(p => p.Key).SequenceEqual(candidate.builds.OrderBy(p => p.Key)))
            throw new InvalidDataException("Mismatched field simulations.");
        var blocks = new List<LeagueBlock>();
        foreach (var item in Schedule())
        {
            var games = new List<LeagueGame>();
            foreach (bool swapped in new[] { false, true })
                foreach (bool challenger in new[] { false, true })
                {
                    string directory = options[challenger ? "--data" : "--reference"];
                    var game = ExperienceStore.Read<LeagueGame>(Path.Combine(directory, $"game-{item.Seed}-{swapped}.json"));
                    if (game.Candidate != challenger || game.Swapped != swapped || game.Failures > 0 || game.Illegal > 0 || game.Conflict)
                        throw new InvalidDataException("Invalid field game.");
                    games.Add(game with { Times = [] });
                }
            var block = new LeagueBlock(item, games.ToArray());
            LeagueReport.Validate(item, block);
            blocks.Add(block);
        }

        ExperimentDirectory.Create(path);
        var delta = blocks.Average(LeagueReport.Delta);
        var interval = LeagueReport.Interval(blocks.Select(LeagueReport.Delta).ToArray());
        Write(path, "field.json", new { Reference = reference.Id, Candidate = candidate.Actor, delta,
            interval.Low, interval.High, blocks });
        Console.WriteLine($"Field change {delta:F4}, interval {interval.Low:F4} to {interval.High:F4}");

        /// <summary>Checks the persisted manifest before opening any individual result.</summary>
        static Inputs Load(string directory, bool challenger)
        {
            var input = ExperienceStore.Read<Inputs>(Path.Combine(directory, "inputs.json"));
            if (input.candidate != challenger || !challenger && input.Id != input.Actor ||
                !input.cases.SequenceEqual(Schedule()) ||
                ExperienceStore.Digest(input) != ExperienceStore.Read<string>(Path.Combine(directory, "identity.json")))
                throw new InvalidDataException("Invalid field manifest.");
            return input;
        }
    }

    /// <summary>Frozen game schedule with actor, opponent and simulation identities.</summary>
    private sealed record Inputs(Dictionary<string, string> builds, LeagueCase[] cases, string Id, string Actor, bool candidate);
}
