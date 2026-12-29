using System.Text.Json;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Strategy;

namespace GameAi.EconomyModel.TrainingApp.Exploration;

/// <summary>Runs only new NN5 experiments, with economy, strategy, composition and military weights frozen.</summary>
internal static class ExplorationTrainingCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.Strict;

    /// <summary>Fits demonstrations and matched-observation corrections, or assesses a frozen final checkpoint.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = PolicyTrainingOptions.Parse(args, "exploration", allowCaseFilter: true);
        bool train = options.Train;
        string split = options.Split;
        var config = JsonSerializer.Deserialize<ExplorationConfiguration>(File.ReadAllText(options.ConfigurationPath), Json) ?? throw new InvalidDataException("Missing NN5 configuration.");
        config.Validate();
        var source = NeonModelBundle.Load(options.BundlePath);
        if (source.CompositionModel is null) throw new InvalidDataException("NN5 requires NN4 composition.");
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
        source.CombatModel!.Save(Path.Combine(output, "combat.json"));
        source.CompositionModel.Save(Path.Combine(output, "composition.json"));
        var model = train ? new NeuralExplorationModel(config.HiddenUnits,
            new double[DenseRankingNetwork.WeightCount(config.HiddenUnits, NeuralExplorationModel.FeatureCount)], config.Seed)
            : NeuralExplorationModel.Load(options.ModelPath!);
        var scenario = new ExplorationScenario();
        bool accepted = !train;
        if (train)
        {
            using var budget = new StrategyTrainingBudget(config.MaximumMatches, config.MaximumSeconds, token);
            var samples = new List<RankingImitationSample>();
            NeuralExplorationModel? best = null;
            int bestPasses = -1;
            var settings = new EconomyNetworkTrainingSettings { Seed = config.Seed, HiddenUnits = config.HiddenUnits,
                Epochs = config.Epochs, LearningRate = 0.02, Generations = 0, Workers = 1 };
            try
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    var bundle = Save(model);
                    var demos = new List<ExplorationResult>();
                    foreach (var episode in training)
                    {
                        budget.StartMatch();
                        var result = scenario.Run(episode, config, bundle, pass == 0, samples, budget.Token);
                        demos.Add(result);
                        Write($"demonstrations-{pass}.json", demos);
                        Progress("demonstration", result);
                    }
                    var random = new Random(config.Seed + pass);
                    var groups = samples.GroupBy(sample => Array.IndexOf(sample.CopyFeatures()[sample.Target], 1.0, 0, 4) + (sample.CopyFeatures()[sample.Target][ExplorationFeatures.IsExpansion] == 1 ? 4 : 0) + (sample.CopyFeatures()[sample.Target][ExplorationFeatures.GroupSize] > 0.04 ? 8 : 0) + (sample.CopyFeatures()[sample.Target][ExplorationFeatures.Information] == 0 ? 16 : 0))
                        .Select(group => { var items = group.ToArray(); random.Shuffle(items); return items.Take(256).ToArray(); }).ToArray();
                    int size = groups.Max(group => group.Length);
                    var fitting = groups.SelectMany(group => Enumerable.Range(0, size).Select(i => group[i % group.Length])).ToArray();
                    var fit = pass == 0 ? RankingImitationTrainer.Train(fitting, NeuralExplorationModel.FeatureCount, settings, cancellationToken: budget.Token)
                        : RankingImitationTrainer.Continue(fitting, NeuralExplorationModel.FeatureCount, model.CopyWeights(), settings, cancellationToken: budget.Token);
                    model = new(config.HiddenUnits, fit.Weights, config.Seed);
                    bundle = Save(model);
                    var checks = new List<ExplorationResult>();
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
        if (!accepted) throw new InvalidOperationException("NN5 validation failed; the saved model is not accepted.");
        if (!train)
        {
            var results = new List<ExplorationResult>();
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var cases = split == "final-test" ? final : validation;
                if (options.Case is string name)
                    cases = [cases.Single(episode => $"{episode.Faction}/{episode.Kind}" == name)];
                foreach (var episode in cases)
                {
                    var result = scenario.Run(episode, config, selected, false, null, token);
                    results.Add(result);
                    Write("report.json", results);
                    Progress(split, result);
                }
            }
            finally { Write("budget.json", new { Matches = results.Count, Seconds = elapsed.Elapsed.TotalSeconds, Split = split }); }
            if (results.Any(result => !result.Passed)) throw new InvalidOperationException("NN5 functional gates failed.");
        }

        /// <summary>Writes one local run artifact without adding repository documentation files.</summary>
        void Write(string name, object value) => TrainingJson.Write(output, name, value, Json);

        /// <summary>Hashes a model using the bundle's line-ending normalization.</summary>
        string Hash(string name) => NeonModelBundle.ComputeHash(File.ReadAllBytes(Path.Combine(output, name)));

        /// <summary>Creates a strict five-model bundle; previous checkpoint files are never rewritten.</summary>
        NeonModelBundle Save(NeuralExplorationModel current)
        {
            current.Save(Path.Combine(output, "exploration.json"));
            Write("bundle.json", new { Format = NeonModelBundle.Schema, EconomyModel = "economy.json", EconomySha256 = Hash("economy.json"),
                StrategyModel = "strategy.json", StrategySha256 = Hash("strategy.json"), CombatModel = "combat.json", CombatSha256 = Hash("combat.json"),
                CompositionModel = "composition.json", CompositionSha256 = Hash("composition.json"),
                ExplorationModel = "exploration.json", ExplorationSha256 = Hash("exploration.json") });
            return NeonModelBundle.Load(Path.Combine(output, "bundle.json"));
        }
    }

    /// <summary>Reports measured discovery, elimination and delivered income without treating commands as completed effects.</summary>
    private static void Progress(string stage, ExplorationResult result) => Console.WriteLine(
        $"{stage} {result.Episode.Faction} {result.Episode.Kind}: {result.Passed}; " +
        $"discovered={result.DiscoveryTick}; eliminated={result.Eliminated}; income={result.RestoredIncomeTick}; " +
        $"loss={result.ScoutLosses}; recovered={result.RecoveryTicks}; rejected={result.Rejections}/{result.EconomyRejections}/{result.CombatRejections}; ticks={result.Match.CompletedTicks}");
}
