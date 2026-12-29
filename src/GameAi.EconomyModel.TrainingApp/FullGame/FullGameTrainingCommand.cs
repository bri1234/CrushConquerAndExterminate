using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Strategy;

namespace GameAi.EconomyModel.TrainingApp.FullGame;

/// <summary>Alternates existing bounded mutation across policies and freezes validation-selected complete bundles.</summary>
internal static class FullGameTrainingCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.StrictWithEnums;

    /// <summary>Registers before running; stores exact per-rollout checkpoints and never promotes the default player.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args,
            ["--config", "--bundle", "--output", "--split", "--record", "--case", "--learning"],
            "--config", "--bundle", "--output");
        bool train = args[0] == "full-game-train";
        string split = options.GetValueOrDefault("--split", "final-test");
        if (train && options.ContainsKey("--split") || split is not ("training" or "validation" or "final-test")) throw new ArgumentException("Invalid split.");
        if (options.ContainsKey("--case") && (train || split == "final-test")) throw new ArgumentException("Case filters are development diagnostics only.");
        bool record = options.GetValueOrDefault("--record", "false") switch
        { "true" => true, "false" => false, _ => throw new ArgumentException("--record requires true or false.") };
        if (train && record) throw new ArgumentException("Record evaluation runs, not optimization.");
        var config = JsonSerializer.Deserialize<FullGameConfiguration>(File.ReadAllText(options["--config"]), Json) ?? throw new InvalidDataException("Missing configuration.");
        if (options.TryGetValue("--learning", out var learning))
            config = config with { OnlineLearning = learning switch { "on" => true, "off" => false,
                _ => throw new ArgumentException("--learning requires on or off.") } };
        config.Validate();
        var source = NeonModelBundle.Load(options["--bundle"]);
        string output = options["--output"];
        ExperimentDirectory.Create(output);
        var current = FullGameBundle.Save(source, Path.Combine(output, "initial"));
        var paths = new Dictionary<string, string> { [current.Id] = "initial/bundle.json" };
        Write("configuration.json", config);
        Write("registration.json", new { Training = config.Episodes("training"), Validation = config.Episodes("validation"), Final = config.Episodes("final-test"),
            InitialBundle = source.Id, Initialization = "Frozen NN6 matched-information imitation checkpoints; no privileged teacher actions",
            Policies = FullGameBundle.Policies, GenerationsPerPolicy = 1, Population = 1, Workers = 1, ExpectedOptimizationMatches = 195,
            Recovery = new { StartingForce = "DeployedBase", InitialResources = 22000, ChangeTick = 6000, Fog = true, Swapped = false,
                SourceObservation = "One existing infantry starts four tiles from the distant source; ordinary fog observations only" },
            ProductionCostPercent = 100, ProductionTimePercent = 100,
            Runtime = Environment.Version.ToString(), Revision = GameRecordingLib.RecordingRevision.TryDetect(),
            Assemblies = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").Order().ToDictionary(path => Path.GetFileName(path)!,
                path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))) });
        var scenario = new FullGameScenario();
        var matches = new List<object>();
        var cache = new Dictionary<(string Bundle, FullGameEpisode Episode), FullGameResult>();
        if (!train)
        {
            var cases = config.Episodes(split);
            if (options.TryGetValue("--case", out string? name))
                cases = [cases.Single(episode => $"{episode.Faction}/{episode.Opponent}" == name)];
            var results = Evaluate(current, cases, split, null);
            Write("report.json", results);
            Write("summary.json", Summary(results));
            Write("score.json", new { Fitness = FullGameResult.Fitness(results, config.MaximumTicks), Functional = results.All(result => result.Functional) });
            if (results.Any(result => !result.Functional)) throw new InvalidOperationException("NN7 functional evaluation failed; retain the run for diagnosis.");
            return;
        }

        using var budget = new StrategyTrainingBudget(config.MaximumMatches, config.MaximumSeconds, token);
        bool complete = false;
        int sequence = 0;
        var selections = new List<object>();
        try
        {
            var timer = Stopwatch.StartNew();
            var benchmark = Evaluate(current, config.Episodes("training").Take(3).ToArray(), "benchmark", budget);
            Write("benchmark.json", new { Matches = benchmark.Count, Seconds = timer.Elapsed.TotalSeconds,
                TicksPerSecond = benchmark.Sum(result => result.Match.CompletedTicks) / timer.Elapsed.TotalSeconds });
            var validation = Evaluate(current, config.Episodes("validation"), "initial-validation", budget);
            double best = FullGameResult.Fitness(validation, config.MaximumTicks);
            Write("selected.json", new { Bundle = paths[current.Id], Fitness = best, Functional = validation.All(result => result.Functional), Complete = false });
            foreach (string policy in FullGameBundle.Policies)
            {
                var frozen = current;
                var settings = new EconomyNetworkTrainingSettings { Seed = config.Seed + sequence++, Workers = 1,
                    Generations = 1, Population = 1, MutationScale = config.MutationScale };
                var optimized = RankingNetworkOptimizer.Optimize(frozen, settings,
                    bundle => FullGameBundle.Weights(bundle, policy),
                    weights =>
                    {
                        string relative = $"candidates/{sequence}-{policy}";
                        var candidate = FullGameBundle.Save(frozen, Path.Combine(output, relative), policy, weights, config.Seed);
                        paths[candidate.Id] = relative + "/bundle.json";
                        return candidate;
                    },
                    (bundle, _) => FullGameResult.Fitness(Evaluate(bundle, config.Episodes("training"), policy + "-training", budget), config.MaximumTicks),
                    cancellationToken: budget.Token);
                // The combined six-policy rollout is the only authority for checkpoint promotion.
                var checks = Evaluate(optimized.Model, config.Episodes("validation"), policy + "-validation", budget);
                double score = FullGameResult.Fitness(checks, config.MaximumTicks);
                bool selected = checks.All(result => result.Functional) && score > best;
                if (selected) { current = optimized.Model; best = score; validation = checks; }
                selections.Add(new { Policy = policy, Candidate = paths[optimized.Model.Id], TrainingFitness = optimized.Fitness,
                    ValidationFitness = score, Selected = selected, Summary = Summary(checks) });
                Write("selection.json", selections);
                Write("selected.json", new { Bundle = paths[current.Id], Fitness = best, Functional = validation.All(result => result.Functional), Complete = false });
            }
            var selectedBundle = FullGameBundle.Save(current, Path.Combine(output, "selected"));
            complete = validation.All(result => result.Functional);
            Write("report.json", validation);
            Write("summary.json", Summary(validation));
            Write("selected.json", new { Bundle = "selected/bundle.json", selectedBundle.Id, Fitness = best, Functional = complete, Complete = true });
            if (!complete) throw new InvalidOperationException("NN7 has no functionally valid validation checkpoint.");
        }
        finally { Write("budget.json", new { budget.Matches, budget.Seconds, Complete = complete }); }

        /// <summary>Persists local evidence; raw traces never enter repository documentation.</summary>
        void Write(string name, object value) => TrainingJson.Write(output, name, value, Json);

        /// <summary>Charges every admitted rollout, including the benchmark and all validation selection matches.</summary>
        List<FullGameResult> Evaluate(NeonModelBundle bundle, FullGameEpisode[] episodes, string stage, StrategyTrainingBudget? limit)
        {
            var results = new List<FullGameResult>();
            foreach (var episode in episodes)
            {
                if (train && cache.TryGetValue((bundle.Id, episode), out var cached))
                {
                    results.Add(cached);
                    continue;
                }
                limit?.StartMatch();
                string? recording = record && episode.Opponent != "recovery" ? Path.Combine(output, "recordings", $"{episode.Seed}") : null;
                var result = scenario.Run(episode, config, bundle, limit?.Token ?? token, recording);
                results.Add(result);
                cache[(bundle.Id, episode)] = result;
                matches.Add(new { Stage = stage, Bundle = paths[bundle.Id], Result = result });
                Write("matches.json", matches);
                Console.WriteLine($"{stage} {episode.Faction}/{episode.Opponent}: {result.Outcome}; functional={result.Functional}; ticks={result.Match.CompletedTicks}; produced={result.ProducedCombatUnits}; responses={result.ResponsesUnderAttack}; rejected={result.Rejections}");
            }
            return results;
        }
    }

    /// <summary>Reports defeats, draws, timeouts and failures separately, including each opponent.</summary>
    private static object Summary(IReadOnlyList<FullGameResult> results) => new
    {
        Cases = results.Count, Functional = results.Count(result => result.Functional),
        Opponents = results.GroupBy(result => result.Episode.Opponent).ToDictionary(group => group.Key,
            group => Enum.GetValues<FullGameOutcome>().ToDictionary(outcome => outcome.ToString(), outcome => group.Count(result => result.Outcome == outcome))),
    };
}
