using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Runs reproducible strategy training and frozen-model evaluation with independent final tasks.</summary>
internal static class StrategyTrainingCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.Strict;

    /// <summary>Parses strict options, fits if requested, and writes paired real-game comparisons.</summary>
    internal static void Run(string[] args, CancellationToken cancellationToken)
    {
        if (args.Length == 0 || args[0] is not ("strategy-train" or "strategy-evaluate"))
        {
            throw new ArgumentException("Use strategy-train/strategy-evaluate with --name value pairs.");
        }
        var options = TrainingArguments.Parse(args, ["--output", "--config", "--model", "--economy-model", "--split"]);
        bool train = args[0] == "strategy-train";
        string selectedSplit = options.GetValueOrDefault("--split") ?? "all";
        if (selectedSplit is not ("all" or "final-test") || train && options.ContainsKey("--split"))
        {
            throw new ArgumentException("--split all/final-test is supported only by strategy-evaluate.");
        }
        if (!options.TryGetValue("--output", out string? output) || train == options.ContainsKey("--model"))
        {
            throw new ArgumentException("--output is required; --model is required only for strategy-evaluate.");
        }
        string configPath = options.GetValueOrDefault("--config") ?? Path.Combine(AppContext.BaseDirectory, "Configuration", "strategy.json");
        var configuration = JsonSerializer.Deserialize<StrategyTrainingConfiguration>(File.ReadAllText(configPath), Json)
            ?? throw new InvalidDataException("Missing strategy training configuration.");
        var episodes = configuration.Episodes();
        var all = episodes.Training.Concat(episodes.Validation).Concat(episodes.Test).ToArray();
        var definitions = all.Select(episode => episode.Faction).Distinct().ToDictionary(faction => faction,
            faction => GameEconomyDefinitions.Capture(faction));
        NeuralEconomyModel economy;
        if (options.TryGetValue("--economy-model", out string? economyPath))
        {
            economy = NeuralEconomyModel.Load(economyPath);
        }
        else
        {
            using Stream stream = typeof(NeonPlayerAi).Assembly.GetManifestResourceStream("Neon.EconomyModel")
                ?? throw new InvalidDataException("Embedded Neon economy model is missing.");
            economy = NeuralEconomyModel.Load(stream);
        }
        NeuralStrategyModel? loaded = train ? null : NeuralStrategyModel.Load(options["--model"]);
        ExperimentDirectory.Create(output);
        Write(output, "configuration.json", configuration);
        Write(output, "episodes.json", new
        {
            Training = episodes.Training, Validation = episodes.Validation, FinalTest = episodes.Test,
            Objective = EconomyHeadlessObjective.Description,
            TaskSource = "Externally fixed phases are evaluated but never published to the strategy bot.",
        });
        economy.Save(Path.Combine(output, "frozen-economy.json"));
        string economyHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(output, "frozen-economy.json"))));
        var factory = new EconomyHeadlessPlayerAiFactory(id: "neon-strategy-training");
        PlayerAiCatalog.Register(factory);
        var evaluator = new StrategyHeadlessEvaluator(factory, economy);
        var timer = Stopwatch.StartNew();
        StrategyTrainingResult? training = null;
        var progress = new List<EconomyTrainingProgress>();
        if (train)
        {
            Console.WriteLine($"Strategy fitting: {episodes.Training.Length} training, {episodes.Validation.Length} validation and {episodes.Test.Length} final-test cases.");
            using var budget = new StrategyTrainingBudget(configuration.MaximumTrainingMatches, configuration.MaximumTrainingSeconds, cancellationToken);
            try
            {
                training = StrategyHeadlessTrainer.Train(evaluator, definitions, episodes.Training, episodes.Validation,
                    configuration.Training, update =>
                    {
                        progress.Add(update);
                        Console.WriteLine($"{update.Phase} {update.Iteration}: {update.Value:F6}");
                    }, model => SaveCheckpoint(model, output), budget.Token, configuration.MaximumSamplesPerStrategy, budget);
            }
            finally
            {
                Write(output, "budget.json", new { budget.Matches, budget.Seconds,
                    configuration.MaximumTrainingMatches, configuration.MaximumTrainingSeconds, Completed = training is not null });
            }
            training.ImitationModel.Save(Path.Combine(output, "imitation.json"));
            Write(output, "demonstrations.json", training.Demonstrations.Select(sample => new
            {
                sample.Target, Features = sample.CopyFeatures(),
            }));
            Write(output, "training.json", new
            {
                Samples = training.Demonstrations.Count, training.InitialLoss, training.FinalLoss,
                training.TrainingFitness, training.ValidationFitness, training.TrainingMatches, training.ValidationMatches,
                FittingSamples = training.Imitation.Sum(group => group.FittingSamples), Strategies = training.Imitation,
                Progress = progress,
            });
        }
        NeuralStrategyModel selected = training?.Model ?? loaded!;
        SaveCheckpoint(selected, output);
        var comparisons = new List<StrategyComparison>();
        foreach (var (split, cases) in new[] { ("training", episodes.Training), ("validation", episodes.Validation), ("final-test", episodes.Test) })
        {
            if (selectedSplit != "all" && split != selectedSplit)
            {
                continue;
            }
            foreach (var episode in cases)
            {
                var referenceDecisions = new List<StrategyDecisionSample>();
                var neuralDecisions = new List<StrategyDecisionSample>();
                var referenceIssues = new List<StrategyExecutionIssue>();
                var neuralIssues = new List<StrategyExecutionIssue>();
                var reference = evaluator.Evaluate(episode, definitions[episode.Faction], cancellationToken: cancellationToken,
                    captureTimeline: true, decisions: referenceDecisions, executionIssues: referenceIssues);
                var neural = evaluator.Evaluate(episode, definitions[episode.Faction], selected, cancellationToken: cancellationToken,
                    captureTimeline: true, decisions: neuralDecisions, executionIssues: neuralIssues);
                comparisons.Add(new(split, episode, reference, neural, referenceDecisions.AsReadOnly(), neuralDecisions.AsReadOnly())
                {
                    ReferenceExecutionIssues = referenceIssues.AsReadOnly(), NeuralExecutionIssues = neuralIssues.AsReadOnly(),
                });
                Console.WriteLine($"{episode.Name}: reference={reference.Evaluation.Fitness:F4}, neural={neural.Evaluation.Fitness:F4}");
            }
        }
        var acceptance = StrategyAcceptance.Evaluate(comparisons, configuration.Acceptance);
        Write(output, "report.json", new
        {
            Format = "neon-strategy-comparison-2", Model = NeuralStrategyModel.Schema,
            Observation = StrategyFeatureEncoder.Schema, Encoder = StrategyCandidateEncoder.Schema, Packages = StrategyCandidates.Schema,
            selected.ParameterCount, selected.HiddenUnits, FrozenEconomySha256 = economyHash,
            FrozenEconomyFeatureCount = economy.FeatureCount, FrozenEconomyParameterCount = economy.ParameterCount,
            Runtime = Environment.Version.ToString(), ProcessorCount = Environment.ProcessorCount,
            Objective = EconomyHeadlessObjective.Description, ValidationSelectsCheckpoints = true,
            acceptance.FinalTestDifference, acceptance.ExecutionPassed, acceptance.IncomePassed, acceptance.ScenarioCoveragePassed,
            acceptance.ReadyForExtendedValidation, Acceptance = acceptance, Thresholds = configuration.Acceptance,
            Promoted = false, TotalSeconds = timer.Elapsed.TotalSeconds,
            Limitations = "Passive opponent, synthetic maps, preliminary external economic tasks; multiple training seeds and active-opponent assessment still required.",
            Episodes = comparisons,
        });
        Console.WriteLine($"Final strategy difference: {acceptance.FinalTestDifference:F6}; screening passed: {acceptance.ReadyForExtendedValidation}. Saved artifacts to {Path.GetFullPath(output)}");
    }

    /// <summary>Replaces a completed selected checkpoint atomically on the same filesystem.</summary>
    private static void SaveCheckpoint(NeuralStrategyModel model, string output)
    {
        string temporary = Path.Combine(output, "strategy-checkpoint.tmp");
        model.Save(temporary);
        File.Move(temporary, Path.Combine(output, "model.json"), overwrite: true);
    }

    /// <summary>Writes readable standalone run artifacts.</summary>
    private static void Write<T>(string output, string name, T value) => TrainingJson.Write(output, name, value, Json);

}
