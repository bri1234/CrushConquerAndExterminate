using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Resumes frozen economy checkpoints using training outcomes and validation-only selection.</summary>
internal static class HeadlessOptimizationCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.StrictWithEnums;
    private static readonly Lazy<EconomyHeadlessPlayerAiFactory> Factory = new(CreateFactory);

    /// <summary>Optimizes development cases only; the command has no final-partition execution option.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--config", "--model", "--output", "--anchors"],
            "--config", "--model", "--output");
        string output = options["--output"];
        var configuration = JsonSerializer.Deserialize<HeadlessTrainingConfiguration>(File.ReadAllText(options["--config"]), Json)
            ?? throw new InvalidDataException("Missing configuration.");
        var partitions = configuration.Episodes();
        byte[] input = File.ReadAllBytes(options["--model"]);
        using var stream = new MemoryStream(input);
        var initial = NeuralEconomyModel.Load(stream);
        var settings = configuration.Training;
        var outputSearch = options.ContainsKey("--anchors") ? new EconomyOutputSearch(initial,
            HeadlessOutputSearchData.Load(options["--anchors"], options["--model"], initial, configuration).Anchors) : null;
        if (initial.FeatureCount != EconomyFeatureEncoder.Count || initial.HiddenUnits != settings.HiddenUnits ||
            initial.Seed != settings.Seed || initial.MaskUpgradeContext != settings.MaskUpgradeContext ||
            settings.CorrectionPasses != 0 || settings.BalanceActions || settings.FocusCorrections)
        {
            throw new ArgumentException("Checkpoint architecture/seed must match; resumed optimization does not fit imitation samples.");
        }
        var definitions = partitions.Training.Select(episode => episode.Faction).Distinct()
            .ToDictionary(faction => faction, faction => GameEconomyDefinitions.Capture(faction));
        ExperimentDirectory.Create(output);
        Write(output, "configuration.json", configuration);
        File.WriteAllBytes(Path.Combine(output, "initial-model.json"), input);
        Write(output, "provenance.json", new
        {
            InitialModelSha256 = Hash(input), ConfigurationSha256 = Hash(File.ReadAllBytes(options["--config"])),
            InitialWeightsHash = WeightsHash(initial), Split = "development", FinalCasesPlayed = 0,
            Search = outputSearch is null ? "all weights" : "projected output weights",
            AnchorEvidenceSha256 = options.ContainsKey("--anchors") ? Hash(File.ReadAllBytes(options["--anchors"])) : null,
            Runtime = Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
                .ToDictionary(path => Path.GetFileName(path)!, path => Hash(File.ReadAllBytes(path))),
        });
        Write(output, "episodes.json", partitions.Training.Select(episode => new { Split = "training", Episode = episode })
            .Concat(partitions.Validation.Select(episode => new { Split = "validation", Episode = episode })));

        var evaluator = new EconomyHeadlessEvaluator(Factory.Value);
        int rollouts = 0;
        var referenceTraining = Evaluate(partitions.Training, null);
        var referenceValidation = Evaluate(partitions.Validation, null);
        var referenceIssues = Issues(partitions.Training, referenceTraining, referenceTraining)
            .Concat(Issues(partitions.Validation, referenceValidation, referenceValidation)).ToArray();
        Write(output, "reference.json", new { Training = referenceTraining, Validation = referenceValidation, Issues = referenceIssues });
        if (referenceIssues.Length > 0) throw new InvalidOperationException("Reference execution failed; see reference.json.");

        var training = new ConcurrentDictionary<string, Assessment>();
        var validation = new Dictionary<string, Assessment>();
        var progress = new List<EconomyTrainingProgress>();
        NeuralEconomyModel selected = initial;
        double bestValidation = double.NegativeInfinity;
        Score(initial);
        Select(initial);
        var initialTraining = training[WeightsHash(initial)];
        var initialValidation = validation[WeightsHash(initial)];
        if (initialTraining.Issues.Count > 0 || initialValidation.Issues.Count > 0)
        {
            throw new InvalidOperationException("The starting checkpoint fails development constraints; inspect its assessments.");
        }
        if (outputSearch is null)
        {
            EconomyNetworkOptimizer.Optimize(initial, settings, (model, cancellation) => Score(model), Report, Select, token);
        }
        else
        {
            outputSearch.Optimize(settings, (model, cancellation) => Score(model), Report, Select, token);
        }

        string selectedHash = WeightsHash(selected);
        var selectedTraining = training[selectedHash];
        var selectedValidation = validation[selectedHash];
        var reloaded = NeuralEconomyModel.Load(Path.Combine(output, "model.json"));
        if (WeightsHash(reloaded) != selectedHash || reloaded.EncoderSchema != selected.EncoderSchema)
        {
            throw new InvalidDataException("Saved checkpoint identity differs from the selected model.");
        }
        var repeatedTraining = Evaluate(partitions.Training, reloaded);
        var repeatedValidation = Evaluate(partitions.Validation, reloaded);
        bool trainingReplay = SameOutcomes(selectedTraining.Outcomes, repeatedTraining);
        bool validationReplay = SameOutcomes(selectedValidation.Outcomes, repeatedValidation);
        Write(output, "report.json", new
        {
            Complete = true, Split = "development", FinalCasesPlayed = 0, ImitationFitted = false,
            InitialModelSha256 = Hash(input), SelectedModelSha256 = Hash(File.ReadAllBytes(Path.Combine(output, "model.json"))),
            InitialWeightsHash = WeightsHash(initial), SelectedWeightsHash = selectedHash,
            InitialTraining = initialTraining, SelectedTraining = selectedTraining,
            InitialValidation = initialValidation, SelectedValidation = selectedValidation,
            ValidationImprovement = selectedValidation.Mean - initialValidation.Mean,
            ReferenceValidationDifference = selectedValidation.Mean - referenceValidation.Average(result => result.Evaluation.Fitness),
            TrainingReplayMatches = trainingReplay, ValidationReplayMatches = validationReplay,
            Rollouts = rollouts, TrainingAssessments = training.Count, ValidationAssessments = validation.Count,
            RejectedTrainingCandidates = training.Values.Count(result => result.Issues.Count > 0),
            RejectedValidationCandidates = validation.Values.Count(result => result.Issues.Count > 0),
            ArchivedComparisonAvailable = false, NN1Accepted = false, Progress = progress,
            Search = outputSearch is null ? "all weights" : "projected output weights",
            ProjectionFallbacks = outputSearch?.ProjectionFallbacks,
        });
        if (!trainingReplay || !validationReplay) throw new InvalidOperationException("Reloaded outcomes changed; see report.json.");
        Console.WriteLine($"Complete: validation improvement {selectedValidation.Mean - initialValidation.Mean:F9}; {rollouts} rollouts; replay matched.");

        /// <summary>Executes only the supplied development partition and counts completed matches.</summary>
        EconomyHeadlessEvaluation[] Evaluate(IReadOnlyList<EconomyHeadlessEpisode> episodes, NeuralEconomyModel? model)
        {
            var outcomes = new EconomyHeadlessEvaluation[episodes.Count];
            for (int index = 0; index < episodes.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var episode = episodes[index];
                outcomes[index] = evaluator.Evaluate(episode, definitions[episode.Faction], model, cancellationToken: token);
                Interlocked.Increment(ref rollouts);
            }
            return outcomes;
        }

        /// <summary>Applies existing NN1 constraints, or execution-only checks for a small pipeline test.</summary>
        IReadOnlyList<string> Issues(IReadOnlyList<EconomyHeadlessEpisode> episodes,
            IReadOnlyList<EconomyHeadlessEvaluation> reference, IReadOnlyList<EconomyHeadlessEvaluation> outcomes) =>
            configuration.UseRecoveryCurriculum ? HeadlessRecoveryAcceptance.Issues(episodes, reference, outcomes) :
                outcomes.Where(result => result.AiFailures != 0 || result.Evaluation.Rejections != 0)
                    .Select(result => $"{result.Evaluation.Episode}: execution failed.").ToArray();

        /// <summary>Ranks admissible candidates by actual training fitness and preserves every failed screen.</summary>
        double Score(NeuralEconomyModel model)
        {
            string hash = WeightsHash(model);
            if (!training.TryGetValue(hash, out var assessment))
            {
                var outcomes = Evaluate(partitions.Training, model);
                assessment = new(outcomes.Average(result => result.Evaluation.Fitness),
                    Issues(partitions.Training, referenceTraining, outcomes), outcomes);
                model.Save(Path.Combine(output, $"candidate-{hash}.json"));
                training[hash] = assessment;
                Write(output, $"training-{hash}.json", assessment);
                Console.WriteLine($"training {hash[..12]}: mean={assessment.Mean:F9}, issues={assessment.Issues.Count}");
            }
            // -1 is an explicit exclusion score, not reported economic fitness. Valid NN1 fitness is above -1.
            return assessment.Issues.Count == 0 ? assessment.Mean : -1;
        }

        /// <summary>Selects on validation only, retaining the starting checkpoint unless an eligible candidate improves.</summary>
        void Select(NeuralEconomyModel model)
        {
            string hash = WeightsHash(model);
            if (validation.ContainsKey(hash)) return;
            var outcomes = Evaluate(partitions.Validation, model);
            var assessment = new Assessment(outcomes.Average(result => result.Evaluation.Fitness),
                Issues(partitions.Validation, referenceValidation, outcomes), outcomes);
            validation.Add(hash, assessment);
            Write(output, $"validation-{hash}.json", assessment);
            if (assessment.Issues.Count == 0 && assessment.Mean > bestValidation)
            {
                selected = model;
                bestValidation = assessment.Mean;
                string temporary = Path.Combine(output, "checkpoint.tmp");
                model.Save(temporary);
                File.Move(temporary, Path.Combine(output, "model.json"), true);
            }
            Console.WriteLine($"validation {hash[..12]}: mean={assessment.Mean:F9}, issues={assessment.Issues.Count}");
        }

        /// <summary>Persists each completed generation before any later evaluation or cancellation.</summary>
        void Report(EconomyTrainingProgress update)
        {
            progress.Add(update);
            Write(output, "progress.json", progress);
            Console.WriteLine($"{update.Phase} {update.Iteration}: {update.Value:F9}");
        }
    }

    /// <summary>Registers one reusable isolated factory before running any matches.</summary>
    private static EconomyHeadlessPlayerAiFactory CreateFactory()
    {
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed), "neon-economy-optimization");
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>Compares complete measured outcomes, excluding only elapsed wall time.</summary>
    private static bool SameOutcomes(IReadOnlyList<EconomyHeadlessEvaluation> expected, IReadOnlyList<EconomyHeadlessEvaluation> actual) =>
        expected.Count == actual.Count && Enumerable.Range(0, expected.Count).All(index =>
            JsonNode.DeepEquals(JsonSerializer.SerializeToNode(expected[index] with { Seconds = 0 }, Json),
                JsonSerializer.SerializeToNode(actual[index] with { Seconds = 0 }, Json)));

    /// <summary>Identifies immutable weights independently of object allocation and worker scheduling.</summary>
    private static string WeightsHash(NeuralEconomyModel model) => Hash(JsonSerializer.SerializeToUtf8Bytes(model.CopyWeights()));

    /// <summary>Hashes exact input or serialized bytes.</summary>
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>Writes complete machine-readable evidence to a caller-owned directory.</summary>
    private static void Write<T>(string output, string name, T value) => TrainingJson.Write(output, name, value, Json);

    /// <summary>Separates actual economic fitness from admissibility and preserves per-case outcomes.</summary>
    private sealed record Assessment(double Mean, IReadOnlyList<string> Issues, EconomyHeadlessEvaluation[] Outcomes);
}
