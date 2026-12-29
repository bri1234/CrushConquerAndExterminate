using System.Text.Json;
using GameCoreLib;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Prevents mixing experimental generations, controller builds or maps across runs.</summary>
internal sealed record LeagueManifest(string mode, int seconds, Dictionary<string, string> builds,
    string Reference, string Candidate, string Previous, LeagueCase[] cases);

/// <summary>Aggregates matched starting sides first. No command in this workflow deploys a checkpoint.</summary>
internal static class LeagueReport
{
    /// <summary>Validates frozen inputs before copying complete blocks into a new bounded job.</summary>
    internal static void Reuse(string previous, string output)
    {
        var old = Manifest(previous);
        var next = Manifest(output);
        if (old.Reference != next.Reference || old.Candidate != next.Candidate || old.Previous != next.Previous ||
            old.mode != next.mode || !old.builds.OrderBy(p => p.Key).SequenceEqual(next.builds.OrderBy(p => p.Key)))
            throw new InvalidDataException("A reused league requires identical builds, models and schedule.");
        foreach (var block in Blocks(previous, old))
            Write(output, $"block-{block.Case.Seed}.json", block);
    }

    /// <summary>Checks fixed schedule identity independently of potentially incomplete results.</summary>
    private static LeagueManifest Manifest(string directory)
    {
        var manifest = JsonSerializer.Deserialize<LeagueManifest>(File.ReadAllText(Path.Combine(directory, "league.json")),
            TrainingJson.CompactStrictWithEnums)!;
        if (!manifest.cases.SequenceEqual(NeonLeague.Schedule(manifest.mode)))
            throw new InvalidDataException("The schedule differs from the registered suite.");
        return manifest;
    }

    /// <summary>Rejects duplicates, mismatched seeds and partial blocks instead of imputing a missing side.</summary>
    private static IEnumerable<LeagueBlock> Blocks(string directory, LeagueManifest manifest)
    {
        foreach (var item in manifest.cases)
        {
            string path = Path.Combine(directory, $"block-{item.Seed}.json");
            if (!File.Exists(path)) continue;
            var block = JsonSerializer.Deserialize<LeagueBlock>(File.ReadAllText(path), TrainingJson.CompactStrictWithEnums)!;
            Validate(item, block);
            yield return block;
        }
    }

    /// <summary>Only terminal games can stop before the declared horizon.</summary>
    internal static void Validate(LeagueCase item, LeagueBlock block)
    {
        if (block.Case != item || block.Games.Length != 4 ||
            block.Games.Select(g => (g.Candidate, g.Swapped)).Distinct().Count() != 4 ||
            block.Games.Any(g => g.Result is not (null or 0 or .5 or 1) || g.Ticks <= 0 ||
                g.Ticks > item.Ticks || g.Result is null && g.Ticks != item.Ticks || g.LastDamage > g.Ticks))
            throw new InvalidDataException($"Invalid paired results for {item.Seed}.");
    }

    /// <summary>Reports unresolved results separately from their neutral comparison points.</summary>
    internal static double Delta(LeagueBlock block) =>
        block.Games.Sum(g => (g.Candidate ? 1 : -1) * (g.Result ?? .5)) / 2;

    /// <summary>Bootstraps independent paired blocks with a reproducible percentile interval.</summary>
    internal static (double Low, double High) Interval(double[] differences)
    {
        if (differences.Length < 2) return (-1, 1);
        var random = new Random(1905);
        var means = new double[10000];
        for (int i = 0; i < means.Length; i++)
        {
            double sum = 0;
            for (int j = 0; j < differences.Length; j++) sum += differences[random.Next(differences.Length)];
            means[i] = sum / differences.Length;
        }
        Array.Sort(means);
        return (means[249], means[9749]);
    }

    /// <summary>Checks the predeclared suite without selecting candidates from confirmation evidence.</summary>
    internal static void Run(string[] args)
    {
        var options = TrainingArguments.ParseRequired(args, "--data", "--output");
        string input = options["--data"];
        string output = options["--output"];
        var manifest = Manifest(input);
        var blocks = Blocks(input, manifest).ToArray();
        if (blocks.Length == 0) throw new InvalidDataException("No complete blocks.");
        ExperimentDirectory.Create(output);
        var games = blocks.SelectMany(b => b.Games).ToArray();
        var reference = games.Where(g => !g.Candidate).ToArray();
        var candidate = games.Where(g => g.Candidate).ToArray();
        var interval = Interval(blocks.Select(Delta).ToArray());
        var barriers = blocks.Where(b => b.Case.Barrier).ToArray();
        var land = blocks.Where(b => !b.Case.Barrier).ToArray();
        var wins = barriers.Where(b => b.Games.Any(g => g.Candidate && g.Result == 1)).Select(b => b.Case.Family);
        var pressure = barriers.Where(b => b.Games.Any(g => g.Candidate && g.Damage > 0)).Select(b => b.Case.Family);
        long oldTime = LearningTrace.P95(reference.SelectMany(g => g.Times));
        long newTime = LearningTrace.P95(candidate.SelectMany(g => g.Times));
        var checks = new Dictionary<string, bool>
        {
            ["Complete"] = blocks.Length == manifest.cases.Length,
            ["FullGames"] = manifest.mode is "fixed" or "extension" or "final",
            ["RecordedCorrectness"] = games.All(g => g.Failures == 0 && g.Illegal == 0 && !g.Conflict),
            ["Strength"] = interval.Low > 0,
            ["Land"] = land.Length > 0 && land.Average(Delta) >= -.05,
            ["Factions"] = Factions.All(f => blocks.Where(b => b.Case.Own == f).Select(Delta).DefaultIfEmpty(-1).Average() >= -.05),
            ["Runtime"] = oldTime > 0 && newTime > 0 && newTime <= oldTime * 1.25
        };
        if (manifest.mode is not ("fixed" or "extension"))
            checks["Barrier"] = barriers.Length > 0 && barriers.Average(Delta) >= .10 &&
                wins.Any(w => pressure.Any(p => w != p));
        checks["Stalls"] = reference.Count(Stalled) > 0 && candidate.Count(Stalled) * 2 <= reference.Count(Stalled)
            && !blocks.Any(b => b.Games.Any(g => !g.Candidate && Stalled(g) &&
                b.Games.Single(c => c.Candidate && c.Swapped == g.Swapped).Result == 0));

        string decision = manifest.mode == "barrier" ? "Short barrier screen only. Keep the final cases reserved." :
            manifest.mode == "extension" ? "Independent replication only. Keep the release gates unchanged." :
            manifest.mode is "explore" or "train" ? "Keep exploration offline" :
            checks.Values.All(pass => pass)
            ? "Review independent fixed and final evidence, fog, ownership and replay checks before promotion"
            : "Keep embedded reference";
        Write(output, "report.json", new { manifest.mode,
            Reference = manifest.mode is "explore" or "train" ? manifest.Candidate : manifest.Reference,
            manifest.Candidate, manifest.Previous, manifest.builds,
            Completed = blocks.Length, Scheduled = manifest.cases.Length, Delta = blocks.Average(Delta), interval.Low, interval.High,
            ReferenceResults = Summary(reference), CandidateResults = Summary(candidate),
            Factions = blocks.GroupBy(b => b.Case.Own).Select(g => new { Faction = g.Key, Results = Compare(g) }),
            Opponents = blocks.GroupBy(b => b.Case.Opponent).Select(g => new { Opponent = g.Key, Results = Compare(g) }),
            Families = blocks.GroupBy(b => b.Case.Family).Select(g => new { Family = g.Key, Results = Compare(g) }),
            checks, decision });
        using var ledger = new StreamWriter(Path.Combine(output, "ledger.csv"));
        ledger.WriteLine("seed,own,enemy,opponent,family,barrier,fog,tech,resources,candidate,swapped,result,ticks,damage,lastDamage,failures,illegal,conflict,hash");
        foreach (var block in blocks)
        {
            var c = block.Case;
            foreach (var g in block.Games)
            {
                string result = g.Result switch { 1 => "win", 0 => "loss", .5 => "draw", _ => "timeout" };
                ledger.WriteLine($"{c.Seed},{c.Own},{c.Enemy},{c.Opponent},{c.Family},{c.Barrier},{c.Fog},{c.Tech},{c.Resources},{g.Candidate},{g.Swapped},{result},{g.Ticks},{g.Damage},{g.LastDamage},{g.Failures},{g.Illegal},{g.Conflict},{g.Hash}");
            }
        }
        Console.WriteLine($"{decision.TrimEnd('.')}. Paired delta {blocks.Average(Delta):F4}, 95% [{interval.Low:F4}, {interval.High:F4}]");
    }

    /// <summary>A short time limit cannot establish a full hour without damage.</summary>
    internal static bool Stalled(LeagueGame game) => game.Result is null &&
        game.Ticks - game.LastDamage >= 3600 * GameRules.TicksPerSecond;

    /// <summary>Reports a subgroup without weighting longer games more heavily.</summary>
    private static object Compare(IEnumerable<LeagueBlock> blocks) => new
    {
        Pairs = blocks.Count(), Delta = blocks.Average(Delta),
        Reference = Summary(blocks.SelectMany(b => b.Games).Where(g => !g.Candidate).ToArray()),
        Candidate = Summary(blocks.SelectMany(b => b.Games).Where(g => g.Candidate).ToArray())
    };

    /// <summary>Distinguishes attempted variety from strategies present in damaging wins.</summary>
    private static object Summary(LeagueGame[] games) => new
    {
        Wins = games.Count(g => g.Result == 1), Losses = games.Count(g => g.Result == 0),
        Draws = games.Count(g => g.Result == .5), Timeouts = games.Count(g => g.Result is null), Stalls = games.Count(Stalled),
        Score = games.Average(g => g.Result ?? .5), Damage = games.Sum(g => (long)g.Damage),
        P95Us = LearningTrace.P95(games.SelectMany(g => g.Times)), Deviations = games.Sum(g => g.Deviations),
        Strategies = games.SelectMany(g => g.Strategies).Distinct().Order(),
        WinningStrategies = games.Where(g => g.Result == 1 && g.Damage > 0).SelectMany(g => g.Strategies).Distinct().Order()
    };
}
