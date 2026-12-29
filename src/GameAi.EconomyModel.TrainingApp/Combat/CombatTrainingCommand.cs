using System.Text.Json;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Strategy;

namespace GameAi.EconomyModel.TrainingApp.Combat;

/// <summary>Fits real-engine group demonstrations, validates checkpoints and evaluates frozen final cases.</summary>
internal static class CombatTrainingCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.Strict;

    /// <summary>Runs NN3 with explicit inputs; raw evidence stays in a new local experiment directory.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = PolicyTrainingOptions.Parse(args, "combat");
        bool train = options.Train;
        string split = options.Split;
        var config = JsonSerializer.Deserialize<CombatTrainingConfiguration>(File.ReadAllText(options.ConfigurationPath), Json)!;
        config.Validate();
        string output = options.OutputDirectory;
        ExperimentDirectory.Create(output);
        var source = NeonModelBundle.Load(options.BundlePath);
        var training = config.Episodes(config.TrainingScenarioSeed, true);
        var validation = config.Episodes(config.ValidationScenarioSeed, true);
        var final = config.Episodes(config.FinalScenarioSeed, true);
        Write("configuration.json", config);
        Write("episodes.json", new { Training = training, Validation = validation, Final = final,
            SourceBundle = source.Id, FeatureSchema = NeuralCombatModel.Encoder, Workers = 1 });
        source.EconomyModel.Save(Path.Combine(output, "economy.json"));
        source.StrategyModel.Save(Path.Combine(output, "strategy.json"));
        var scenario = new CombatScenario();
        var model = train ? new NeuralCombatModel(config.HiddenUnits,
            new double[DenseRankingNetwork.WeightCount(config.HiddenUnits, NeuralCombatModel.FeatureCount)], config.TrainingSeed) : NeuralCombatModel.Load(options.ModelPath!);
        bool trainingPassed = !train;
        if (train)
        {
            using var budget = new StrategyTrainingBudget(config.MaximumTrainingMatches, config.MaximumTrainingSeconds, token);
            var samples = new List<RankingImitationSample>();
            var settings = new EconomyNetworkTrainingSettings { HiddenUnits = config.HiddenUnits, Seed = config.TrainingSeed,
                Epochs = config.Epochs, LearningRate = 0.02, Generations = 0, Workers = 1 };
            NeuralCombatModel? best = null;
            int bestPasses = -1;
            try
            {
                for (int pass = 0; pass < config.TrainingPasses; pass++)
                {
                    var bundle = SaveBundle(model);
                    var demonstrations = new List<CombatRunResult>();
                    foreach (var episode in training)
                    {
                        budget.StartMatch();
                        var result = scenario.Run(episode, model, bundle, pass == 0, samples, budget.Token);
                        demonstrations.Add(result);
                        Write($"demonstrations-{pass}.json", demonstrations);
                        Console.WriteLine($"demonstration {pass} {episode.Faction} {episode.Kind}: {result.Passed}");
                    }
                    var random = new Random(config.TrainingSeed + pass);
                    var augmentation = CombatContextSamples.Augment(samples, config.TrainingSeed + pass);
                    var groups = samples.Concat(augmentation).GroupBy(sample =>
                        {
                            var features = sample.CopyFeatures()[sample.Target];
                            return (Action: Array.IndexOf(features, 1.0, 0, 7), Air: features[CombatFeatures.EnemyAircraft] > 0,
                                DistantEconomy: features[CombatFeatures.EconomicTarget] >= 0.6 && features[CombatFeatures.HomeDistance] > 0.5);
                        })
                        .Select(group => { var examples = group.ToArray(); random.Shuffle(examples); return examples.Take(384).ToArray(); }).ToArray();
                    int size = groups.Max(group => group.Length);
                    var fitting = groups.SelectMany(group => Enumerable.Range(0, size).Select(i => group[i % group.Length])).ToArray();
                    var fit = pass == 0 ? RankingImitationTrainer.Train(fitting, NeuralCombatModel.FeatureCount, settings, cancellationToken: budget.Token)
                        : RankingImitationTrainer.Continue(fitting, NeuralCombatModel.FeatureCount, model.CopyWeights(), settings, cancellationToken: budget.Token);
                    model = new(config.HiddenUnits, fit.Weights, config.TrainingSeed);
                    bundle = SaveBundle(model);
                    var checks = new List<CombatRunResult>();
                    foreach (var episode in validation)
                    {
                        budget.StartMatch();
                        var result = scenario.Run(episode, model, bundle, false, null, budget.Token);
                        checks.Add(result);
                        Console.WriteLine($"validation {pass} {episode.Faction} {episode.Kind}: {result.Passed} tick={result.Match.CompletedTicks} actions={string.Join(',', result.Actions.Keys)}");
                    }
                    Write($"validation-{pass}.json", checks);
                    Write($"fit-{pass}.json", new { Samples = samples.Count, CounterfactualSamples = augmentation.Count, fit.InitialLoss, fit.FinalLoss });
                    int passes = checks.Count(result => result.Passed);
                    if (passes > bestPasses) { bestPasses = passes; best = model; }
                    model.Save(Path.Combine(output, $"checkpoint-{pass}.json"));
                }
                model = best!;
                trainingPassed = bestPasses == validation.Length;
                Write("training.json", new { Samples = samples.Count, ValidationPassed = bestPasses, ValidationCases = validation.Length });
            }
            finally { Write("budget.json", new { budget.Matches, budget.Seconds }); }
        }
        var selected = SaveBundle(model);
        if (!trainingPassed) throw new InvalidOperationException("Combat validation failed; the saved checkpoint is not accepted.");
        if (!train)
        {
            var checks = new List<CombatRunResult>();
            foreach (var episode in split == "final-test" ? final : validation)
            {
                var result = scenario.Run(episode, model, selected, false, null, token);
                checks.Add(result);
                Write("report.json", checks);
                Console.WriteLine($"{split} {episode.Faction} {episode.Kind}: {result.Passed} tick={result.Match.CompletedTicks}");
            }
            if (checks.Any(result => !result.Passed)) throw new InvalidOperationException("Combat functional gates failed; inspect report.json.");
        }

        /// <summary>Writes a local artifact without creating documentation reports.</summary>
        void Write(string name, object value) => TrainingJson.Write(output, name, value, Json);

        /// <summary>Pins the models used by ordinary opening matches with normalized checksums.</summary>
        NeonModelBundle SaveBundle(NeuralCombatModel current)
        {
            current.Save(Path.Combine(output, "combat.json"));
            Write("bundle.json", new { Format = NeonModelBundle.Schema, EconomyModel = "economy.json", EconomySha256 = Hash("economy.json"),
                StrategyModel = "strategy.json", StrategySha256 = Hash("strategy.json"), CombatModel = "combat.json", CombatSha256 = Hash("combat.json") });
            return NeonModelBundle.Load(Path.Combine(output, "bundle.json"));
        }

        /// <summary>Hashes a model using the bundle's line-ending normalization.</summary>
        string Hash(string name) => NeonModelBundle.ComputeHash(File.ReadAllBytes(Path.Combine(output, name)));
    }
}
