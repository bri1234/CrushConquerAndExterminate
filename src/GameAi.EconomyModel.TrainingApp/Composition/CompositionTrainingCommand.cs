using System.Text.Json;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Strategy;

namespace GameAi.EconomyModel.TrainingApp.Composition;

/// <summary>Runs only new NN4 experiments, with economy, package strategy and military weights frozen.</summary>
internal static class CompositionTrainingCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.Strict;

    /// <summary>Fits demonstrations and matched-observation corrections, or assesses a frozen final checkpoint.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = PolicyTrainingOptions.Parse(args, "composition");
        bool train = options.Train;
        string split = options.Split;
        var config = JsonSerializer.Deserialize<CompositionConfiguration>(File.ReadAllText(options.ConfigurationPath), Json) ?? throw new InvalidDataException("Missing NN4 configuration.");
        config.Validate();
        var source = NeonModelBundle.Load(options.BundlePath);
        if (source.CombatModel is null) throw new InvalidDataException("NN4 requires NN3 combat.");
        string output = options.OutputDirectory;
        ExperimentDirectory.Create(output);
        var training = config.Episodes(config.TrainingSeed, 0);
        var validation = config.Episodes(config.ValidationSeed, 1);
        var final = config.Episodes(config.FinalSeed, 2);
        Write("configuration.json", config);
        Write("episodes.json", new { Training = training, Validation = validation, Final = final, SourceBundle = source.Id,
            ProductionCostPercent = 100, ProductionTimePercent = 100, Workers = 1 });
        source.EconomyModel.Save(Path.Combine(output, "economy.json"));
        source.StrategyModel.Save(Path.Combine(output, "strategy.json"));
        source.CombatModel.Save(Path.Combine(output, "combat.json"));
        var model = train ? new NeuralCompositionModel(config.HiddenUnits,
            new double[DenseRankingNetwork.WeightCount(config.HiddenUnits, NeuralCompositionModel.FeatureCount)], config.Seed)
            : NeuralCompositionModel.Load(options.ModelPath!);
        var scenario = new CompositionScenario();
        bool accepted = !train;
        if (train)
        {
            using var budget = new StrategyTrainingBudget(config.MaximumMatches, config.MaximumSeconds, token);
            var samples = CompositionCapabilitySamples.Create().ToList();
            NeuralCompositionModel? best = null;
            int bestPasses = -1;
            var settings = new EconomyNetworkTrainingSettings { Seed = config.Seed, HiddenUnits = config.HiddenUnits,
                Epochs = config.Epochs, LearningRate = 0.02, Generations = 0, Workers = 1 };
            try
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    var bundle = Save(model);
                    var demos = new List<CompositionResult>();
                    foreach (var episode in training)
                    {
                        budget.StartMatch();
                        var result = scenario.Run(episode, config, bundle, pass == 0, samples, budget.Token);
                        demos.Add(result);
                        Write($"demonstrations-{pass}.json", demos);
                        Progress("demonstration", result);
                    }
                    var random = new Random(config.Seed + pass);
                    var groups = samples.GroupBy(sample => ActionIndex(sample.CopyFeatures()[sample.Target]))
                        .Select(group => { var items = group.ToArray(); random.Shuffle(items); return items.Take(256).ToArray(); }).ToArray();
                    int size = groups.Max(group => group.Length);
                    var fitting = groups.SelectMany(group => Enumerable.Range(0, size).Select(i => group[i % group.Length])).ToArray();
                    var fit = pass == 0 ? RankingImitationTrainer.Train(fitting, NeuralCompositionModel.FeatureCount, settings, cancellationToken: budget.Token)
                        : RankingImitationTrainer.Continue(fitting, NeuralCompositionModel.FeatureCount, model.CopyWeights(), settings, cancellationToken: budget.Token);
                    model = new(config.HiddenUnits, fit.Weights, config.Seed);
                    bundle = Save(model);
                    var checks = new List<CompositionResult>();
                    foreach (var episode in validation)
                    {
                        budget.StartMatch();
                        var result = scenario.Run(episode, config, bundle, false, null, budget.Token);
                        checks.Add(result);
                        Write($"validation-{pass}.json", checks);
                        Progress("validation", result);
                    }
                    model.Save(Path.Combine(output, $"checkpoint-{pass}.json"));
                    Write($"fit-{pass}.json", new { Samples = samples.Count, fit.InitialLoss, fit.FinalLoss });
                    int passed = checks.Count(result => result.Passed);
                    if (passed > bestPasses) { best = model; bestPasses = passed; }
                }
                model = best!;
                accepted = bestPasses == validation.Length;
                Write("training.json", new { Samples = samples.Count, ValidationPassed = bestPasses, ValidationCases = validation.Length });
            }
            finally { Write("budget.json", new { budget.Matches, budget.Seconds }); }
        }
        var selected = Save(model);
        if (!accepted) throw new InvalidOperationException("NN4 validation failed; the saved model is not accepted.");
        if (!train)
        {
            var results = new List<CompositionResult>();
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                foreach (var episode in split == "final-test" ? final : validation)
                {
                    var result = scenario.Run(episode, config, selected, false, null, token);
                    results.Add(result);
                    Write("report.json", results);
                    Progress(split, result);
                }
            }
            finally { Write("budget.json", new { Matches = results.Count, Seconds = elapsed.Elapsed.TotalSeconds, Split = split }); }
            if (results.Any(result => !result.Passed)) throw new InvalidOperationException("NN4 functional gates failed.");
        }

        /// <summary>Writes one local run artifact without adding repository documentation files.</summary>
        void Write(string name, object value) => TrainingJson.Write(output, name, value, Json);

        /// <summary>Hashes a model using the bundle's line-ending normalization.</summary>
        string Hash(string name) => NeonModelBundle.ComputeHash(File.ReadAllBytes(Path.Combine(output, name)));

        /// <summary>Creates a strict four-model bundle; previous checkpoint files are never rewritten.</summary>
        NeonModelBundle Save(NeuralCompositionModel current)
        {
            current.Save(Path.Combine(output, "composition.json"));
            Write("bundle.json", new { Format = NeonModelBundle.Schema, EconomyModel = "economy.json", EconomySha256 = Hash("economy.json"),
                StrategyModel = "strategy.json", StrategySha256 = Hash("strategy.json"), CombatModel = "combat.json", CombatSha256 = Hash("combat.json"),
                CompositionModel = "composition.json", CompositionSha256 = Hash("composition.json") });
            return NeonModelBundle.Load(Path.Combine(output, "bundle.json"));
        }
    }

    /// <summary>Balances the seven original actions and the three added capability actions independently.</summary>
    private static int ActionIndex(double[] features)
    {
        for (int index = 64; index < 67; index++)
            if (features[index] == 1) return index;
        return Array.IndexOf(features, 1.0, 48, 7);
    }

    /// <summary>Prints measured production rather than treating a selected target as a completed goal.</summary>
    private static void Progress(string stage, CompositionResult result) => Console.WriteLine(
        $"{stage} {result.Episode.Faction} {result.Episode.Kind}: {result.Passed}; " +
        $"small={result.BeforeChange.Basic}/{result.BeforeChange.Secondary}/{result.BeforeChange.Vehicles}; " +
        $"large={result.BeforeLoss.Basic}/{result.BeforeLoss.Secondary}/{result.BeforeLoss.Vehicles}; " +
        $"final={result.Final.Basic}/{result.Final.Secondary}/{result.Final.Vehicles}; loss={result.AppliedLosses}; rejected={result.Rejections}");
}
