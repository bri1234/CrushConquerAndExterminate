using GameAi.AiBotNeon;
using System.Diagnostics;
using System.Text.Json;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Runs real-game training, saved-model evaluation and timing probes with reproducible artifacts.</summary>
internal static class HeadlessTrainingCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.StrictWithEnums;

    /// <summary>Parses strict options and keeps held-out cases outside all demonstration and optimization steps.</summary>
    public static void Run(string[] args, CancellationToken cancellationToken)
    {
        if (args.Length == 0 || args[0] is not ("headless-train" or "headless-evaluate" or "headless-benchmark" or "headless-reference"))
        {
            throw new ArgumentException("Use a headless command followed by --name value pairs.");
        }
        var options = TrainingArguments.Parse(args, ["--output", "--config", "--model", "--baseline", "--split"]);
        if (!options.TryGetValue("--output", out string? output) || (args[0] == "headless-evaluate") != options.ContainsKey("--model"))
        {
            throw new ArgumentException("--output is required; --model is required only for headless-evaluate.");
        }
        string path = options.GetValueOrDefault("--config") ?? Path.Combine(AppContext.BaseDirectory, "Configuration", "headless.json");
        var configuration = JsonSerializer.Deserialize<HeadlessTrainingConfiguration>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("Missing headless training configuration.");
        var episodes = configuration.Episodes();
        string split = options.GetValueOrDefault("--split", "all");
        if (split is not ("all" or "training" or "validation" or "final-test" or "development") ||
            args[0] == "headless-train" && split is not ("all" or "development"))
        {
            throw new ArgumentException("Use --split all/training/validation/final-test/development; fitting permits all or development.");
        }
        ExperimentDirectory.Create(output);
        Write(output, "configuration.json", configuration);
        var definitions = episodes.Training.Concat(episodes.Validation).Concat(episodes.Evaluation).Select(episode => episode.Faction).Distinct()
            .ToDictionary(faction => faction, faction => GameEconomyDefinitions.Capture(faction));
        Write(output, "episodes.json", episodes.Training.Concat(episodes.Validation).Concat(episodes.Evaluation).Select(episode => new
        {
            Episode = episode,
            Split = episodes.Training.Contains(episode) ? "training" :
                episodes.Validation.Contains(episode) ? "validation" : "final-test",
        }));
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed));
        PlayerAiCatalog.Register(factory);
        var evaluator = new EconomyHeadlessEvaluator(factory);
        NeuralEconomyModel? baseline = options.TryGetValue("--baseline", out string? baselinePath) ? NeuralEconomyModel.Load(baselinePath) : null;
        if (args[0] == "headless-benchmark")
        {
            Benchmark(evaluator, configuration, episodes.Training, definitions, output, cancellationToken, baseline is not null);
            return;
        }

        var cases = (split switch
        {
            "training" => episodes.Training,
            "validation" => episodes.Validation,
            "final-test" => episodes.Evaluation,
            "development" => episodes.Training.Concat(episodes.Validation).ToArray(),
            _ => episodes.Training.Concat(episodes.Validation).Concat(episodes.Evaluation).ToArray(),
        });
        if (args[0] == "headless-reference")
        {
            var reports = new List<EconomyHeadlessEvaluation>();
            foreach (var episode in cases)
            {
                var report = evaluator.Evaluate(episode, definitions[episode.Faction], cancellationToken: cancellationToken, captureTimeline: true);
                reports.Add(report);
                Write(output, "report.json", new { Complete = false, Split = split, Episodes = reports });
                Console.WriteLine($"{episode.Name}: fitness={report.Evaluation.Fitness:F4}, income={report.Evaluation.Income}, issues={report.Evaluation.Rejections}, losses={report.LossesApplied}, depletion={report.Depletion.DepletionTick}");
            }
            Write(output, "report.json", new { Complete = true, Split = split, Episodes = reports });
            return;
        }

        var timer = Stopwatch.StartNew();
        var progress = new List<EconomyTrainingProgress>();
        var references = new Dictionary<string, EconomyHeadlessEvaluation>();
        EconomyNetworkTrainingResult? training = null;
        NeuralEconomyModel model;
        if (args[0] == "headless-train")
        {
            Console.WriteLine($"Full headless training: {episodes.Training.Length} training, {episodes.Validation.Length} validation, {episodes.Evaluation.Length} final test cases; {configuration.Training.HiddenUnits * (EconomyFeatureEncoder.Count + 2)} parameters.");
            EconomyHeadlessEvaluation[]? validationReferences = null;
            int validationAttempt = 0;
            training = new EconomyHeadlessTrainer(evaluator).Train(episodes.Training, definitions, configuration.Training,
                update =>
                {
                    progress.Add(update);
                    Write(output, "progress.json", progress);
                    Console.WriteLine($"{update.Phase} {update.Iteration}: {update.Value:F6} (elapsed {timer.Elapsed.TotalSeconds:F1}s)");
                }, checkpoint => Save(checkpoint, output), report =>
                {
                    lock (references)
                    {
                        references.Add(report.Evaluation.Episode, report);
                        Write(output, "reference-progress.json", references.OrderBy(pair => pair.Key).ToDictionary(pair => pair.Key, pair => pair.Value));
                        Console.WriteLine($"reference {report.Evaluation.Episode}: fitness={report.Evaluation.Fitness:F4}, income={report.Evaluation.Income}, issues={report.Evaluation.Rejections}, {report.Seconds:F2}s");
                        if (configuration.UseRecoveryCurriculum && references.Count == episodes.Training.Length)
                        {
                            var controls = episodes.Training.Select(episode => references[episode.Name]).ToArray();
                            var issues = HeadlessRecoveryAcceptance.Issues(episodes.Training, controls, controls);
                            Write(output, "reference-acceptance.json", new { Passed = issues.Count == 0, Issues = issues });
                            if (issues.Count > 0)
                            {
                                throw new InvalidOperationException("NN1 reference execution failed; see reference-acceptance.json. Fitting has not started.");
                            }
                        }
                    }
                }, cancellationToken, episodes.Validation, configuration.UseRecoveryCurriculum ? outcomes =>
                {
                    validationReferences ??= episodes.Validation.Select(episode => evaluator.Evaluate(episode,
                        definitions[episode.Faction], cancellationToken: cancellationToken)).ToArray();
                    var issues = HeadlessRecoveryAcceptance.Issues(episodes.Validation, validationReferences, outcomes);
                    Write(output, $"validation-screen-{validationAttempt++}.json", new
                    {
                        Passed = issues.Count == 0, Issues = issues,
                        MeanFitness = outcomes.Average(result => result.Evaluation.Fitness),
                        Outcomes = outcomes, References = validationReferences,
                    });
                    return issues.Count == 0;
                } : null);
            model = training.Model;
            training.ImitationModel.Save(Path.Combine(output, "imitation.json"));
            Write(output, "training.json", new { training.Samples, training.InitialLoss, training.FinalLoss, training.TrainingFitness, training.TrainingMatches, training.ValidationMatches, training.ValidationAccepted, ValidationReferenceMatches = validationReferences?.Length ?? 0, training.Progress });
        }
        else
        {
            model = NeuralEconomyModel.Load(options["--model"]);

        }
        if (training?.ValidationAccepted == false)
        {
            Write(output, "development-rejected.json", new { Accepted = false, FinalCasesPlayed = 0,
                Reason = "No checkpoint met the unchanged validation execution and regression limits. Saved weights are diagnostic only." });
            throw new InvalidOperationException("Development qualification failed; final tests were not played. See validation-screen files.");
        }
        double trainingSeconds = training is null ? 0 : timer.Elapsed.TotalSeconds;
        Save(model, output);
        var rows = new Comparison[cases.Length];
        int comparisonMatches = 0;
        Parallel.For(0, cases.Length, new ParallelOptions
        {
            MaxDegreeOfParallelism = configuration.Training.Workers, CancellationToken = cancellationToken,
        }, index =>
        {
            var episode = cases[index];
            bool cachedReference = references.TryGetValue(episode.Name, out var reference);
            reference ??= evaluator.Evaluate(episode, definitions[episode.Faction], cancellationToken: cancellationToken, captureTimeline: true);
            var neural = evaluator.Evaluate(episode, definitions[episode.Faction], model, cancellationToken: cancellationToken, captureTimeline: true);
            bool reuseImitation = training is not null && ReferenceEquals(model, training.ImitationModel);
            var imitation = training is null ? null : reuseImitation ? neural :
                evaluator.Evaluate(episode, definitions[episode.Faction], training.ImitationModel, cancellationToken: cancellationToken);
            var original = baseline is null ? null : evaluator.Evaluate(episode, definitions[episode.Faction], baseline,
                cancellationToken: cancellationToken, captureTimeline: true);
            bool validation = episodes.Validation.Contains(episode);
            rows[index] = new(episode.Name, episodes.Evaluation.Contains(episode), reference, neural, imitation, validation, original);
            Interlocked.Add(ref comparisonMatches, 1 + (cachedReference ? 0 : 1) +
                (training is null || reuseImitation ? 0 : 1) + (baseline is null ? 0 : 1));
            Console.WriteLine($"{episode.Name}: reference={reference.Evaluation.Fitness:F4}, neural={neural.Evaluation.Fitness:F4}, income={neural.Evaluation.Income}");
        });
        var heldOut = rows.Where(row => row.HeldOut).ToArray();
        var assessed = heldOut.Length > 0 ? heldOut : rows;
        Write(output, "report.json", new
        {
            Format = "headless-economy-comparison-2", Environment = "GameCoreLib.Headless.HeadlessMatch",
            Scope = "Neon opening, placement and gathering; dynamic strategy, reserves and scripted loss exercises; passive distant opponent; no attack strategy.",
            Fitness = EconomyHeadlessObjective.Description,
            Encoder = model.EncoderSchema, Candidates = model.IsLegacy ? "economy-candidates-1" : EconomyActionCandidates.Schema,
            CheckpointSelection = "Validation only; final tests never select weights.",
            Split = split,
            model.ParameterCount, model.HiddenUnits, Runtime = Environment.Version.ToString(), ProcessorCount = Environment.ProcessorCount,
            TrainingMatches = training?.TrainingMatches ?? 0,
            ValidationSelectionMatches = training?.ValidationMatches ?? 0,
            ComparisonMatches = comparisonMatches,
            TrainingSeconds = trainingSeconds, TotalSeconds = timer.Elapsed.TotalSeconds,
            HeldOutReference = heldOut.Length == 0 ? (double?)null : heldOut.Average(row => row.Reference.Evaluation.Fitness),
            HeldOutNeural = heldOut.Length == 0 ? (double?)null : heldOut.Average(row => row.Neural.Evaluation.Fitness),
            Acceptance = HeadlessTrainingAcceptance.Assess(cases.Where(episode => assessed.Any(row => row.Episode == episode.Name)).ToArray(),
                assessed.Select(row => row.Reference).ToArray(), assessed.Select(row => row.Neural).ToArray(),
                baseline is null ? null : assessed.Select(row => row.Baseline!).ToArray()), Episodes = rows,
        });
        Console.WriteLine($"Assessment mean: reference={assessed.Average(row => row.Reference.Evaluation.Fitness):F4}, neural={assessed.Average(row => row.Neural.Evaluation.Fitness):F4}; training {trainingSeconds:F1}s.");
        Console.WriteLine($"Saved full-game weights and results to {Path.GetFullPath(output)}");
    }

    /// <summary>Measures representative serial and parallel reference matches before estimating the configured training cost.</summary>
    private static void Benchmark(EconomyHeadlessEvaluator evaluator, HeadlessTrainingConfiguration configuration,
        EconomyHeadlessEpisode[] episodes, Dictionary<GameSpriteFaction, EconomyDefinitions> definitions, string output,
        CancellationToken token, bool includeBaseline)
    {
        var representative = episodes.OrderByDescending(episode => episode.MaximumTicks).ToArray();
        var serial = evaluator.Evaluate(representative[0], definitions[representative[0].Faction], cancellationToken: token);
        Console.WriteLine($"Serial: {serial.Seconds:F2}s for {serial.Ticks} ticks ({serial.Ticks / serial.Seconds:F0} ticks/s).");
        int workers = Math.Min(configuration.Training.Workers, episodes.Length);
        var reports = new EconomyHeadlessEvaluation[workers];
        var timer = Stopwatch.StartNew();
        Parallel.For(0, workers, new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = token }, index =>
        {
            reports[index] = evaluator.Evaluate(representative[index], definitions[representative[index].Faction], cancellationToken: token);
        });
        double parallelSeconds = timer.Elapsed.TotalSeconds;
        int generations = configuration.Training.Generations;
        int population = configuration.Training.Population;
        int corrections = configuration.Training.CorrectionPasses;
        var partitions = configuration.Episodes();
        int validationMatches = partitions.Validation.Length * (generations + corrections + 1);
        int trainingMatches = episodes.Length * (3 + corrections + generations * population) + validationMatches;
        int comparisonMatches = episodes.Length * 2 + (partitions.Validation.Length + partitions.Evaluation.Length) * 3 +
            (includeBaseline ? episodes.Length + partitions.Validation.Length + partitions.Evaluation.Length : 0);
        double parallelMatchCost = parallelSeconds / workers;
        double populationRounds = Math.Ceiling((double)population / configuration.Training.Workers);
        double estimate = parallelMatchCost * episodes.Length + serial.Seconds * (episodes.Length * (2 + corrections) + validationMatches) +
            populationRounds * generations * episodes.Length * parallelSeconds + parallelMatchCost * comparisonMatches;
        Write(output, "benchmark.json", new { serial, Parallel = reports, ParallelSeconds = parallelSeconds,
            Workers = workers, TrainingMatches = trainingMatches, ComparisonMatches = comparisonMatches,
            EstimatedTotalSeconds = estimate, Notes = "Upper match-count bounds include correction passes, validation and possible selected-checkpoint reassessment. Long-horizon reference timing extrapolation excludes fitting and varies with units, routes and contention." });
        Console.WriteLine($"Parallel: {workers} matches in {parallelSeconds:F2}s. Configured training/comparison: {trainingMatches + comparisonMatches} matches, roughly {estimate / 60:F1} minutes, plus imitation fitting.");
    }

    /// <summary>Replaces the completed model checkpoint atomically.</summary>
    private static void Save(NeuralEconomyModel model, string output)
    {
        string temporary = Path.Combine(output, "checkpoint.tmp");
        model.Save(temporary);
        File.Move(temporary, Path.Combine(output, "model.json"), true);
    }

    /// <summary>Writes a detached readable artifact.</summary>
    private static void Write<T>(string output, string name, T value) => TrainingJson.Write(output, name, value, Json);

    /// <summary>Records paired cases; held-out rows never select weights.</summary>
    private sealed record Comparison(string Episode, bool HeldOut, EconomyHeadlessEvaluation Reference,
        EconomyHeadlessEvaluation Neural, EconomyHeadlessEvaluation? Imitation, bool Validation, EconomyHeadlessEvaluation? Baseline);
}
