using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Fits dynamic-demand teacher trajectories while replaying the frozen model's fixed-demand decisions.</summary>
internal static class StrategyEconomyRepairCommand
{
    /// <summary>Records training-only inputs before bounded fine-tuning; no default model is changed.</summary>
    internal static void Run(string[] args, CancellationToken cancellationToken)
    {
        var options = TrainingArguments.ParseRequired(args, "--strategy-config", "--economy-config", "--model", "--output");
        var json = TrainingJson.StrictWithEnums;
        var strategy = JsonSerializer.Deserialize<StrategyTrainingConfiguration>(File.ReadAllText(options["--strategy-config"]), json)!;
        var economy = JsonSerializer.Deserialize<HeadlessTrainingConfiguration>(File.ReadAllText(options["--economy-config"]), json)!;
        var dynamicCases = strategy.Episodes().Training;
        var fixedCases = economy.Episodes().Training;
        if (dynamicCases.Length + fixedCases.Length > 256) throw new ArgumentException("Repair exceeds 256 training matches.");
        var initial = NeuralEconomyModel.Load(options["--model"]);
        string output = options["--output"];
        ExperimentDirectory.Create(output);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromHours(2));
        var token = budget.Token;
        var settings = new EconomyNetworkTrainingSettings
        {
            Seed = initial.Seed, HiddenUnits = initial.HiddenUnits, Epochs = 12,
            LearningRate = 0.005, Generations = 0, Workers = 1,
        };
        Write("registration.json", new { DynamicCases = dynamicCases, FixedCases = fixedCases, Settings = settings,
            MaximumTrainingMatches = 256, MaximumTrainingSeconds = 7200, MaximumSamplesPerCase = 256,
            InitialSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(options["--model"]))),
            Runtime = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").ToDictionary(path => Path.GetFileName(path)!,
                path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))) });
        var factory = new EconomyHeadlessPlayerAiFactory(id: "neon-dynamic-economy-repair");
        PlayerAiCatalog.Register(factory);
        var evaluator = new EconomyHeadlessEvaluator(factory);
        var examples = new List<RankingImitationSample>();
        var reports = new List<object>();
        foreach (bool dynamic in new[] { false, true })
        {
            foreach (var episode in dynamic ? dynamicCases : fixedCases)
            {
                var definitions = GameEconomyDefinitions.Capture(episode.Faction);
                var samples = new List<RankingImitationSample>();
                var result = evaluator.Evaluate(episode, definitions, cancellationToken: token,
                    playerFactory: setup =>
                    {
                        if (!dynamic)
                            return new EconomyHeadlessPlayerAi(setup, definitions, episode, initial,
                                controller: new NeonEconomyTrainingController(setup.RandomSeed), decisionObserver: Observe);
                        var player = new StrategyHeadlessPlayerAi(setup, definitions, episode.DecisionIntervalTicks, initial, null, null);
                        var manager = player.Commander.Managers.OfType<EconomyManager>().Single();
                        manager.TrainingPolicy = new ReferenceEconomyPolicy();
                        manager.DecisionObserver = Observe;
                        return player;
                    });
                // Keep complete action diversity rather than letting long runs of waiting dominate the fit.
                var groups = samples.GroupBy(sample => sample.Target).ToArray();
                foreach (var group in groups)
                {
                    var choices = group.ToArray();
                    int count = Math.Min(choices.Length, Math.Max(1, 256 / groups.Length));
                    for (int i = 0; i < count; i++) examples.Add(choices[i * choices.Length / count]);
                }
                reports.Add(new { episode.Name, Dynamic = dynamic, Samples = samples.Count, Result = result });
                Write("trajectories.json", reports);
                Console.WriteLine($"{episode.Name}: dynamic={dynamic}, samples={samples.Count}, fitness={result.Evaluation.Fitness:F4}");

                /// <summary>Captures only the actor's executed legal choice on its permitted current observations.</summary>
                void Observe(EconomyDecisionContext context, IReadOnlyList<EconomyActionCandidate> candidates, EconomyDecision decision)
                {
                    if (candidates.Count < 2) return;
                    var action = decision.Actions.FirstOrDefault()?.Action;
                    int index = -1;
                    for (int i = 0; i < candidates.Count; i++)
                        if (candidates[i].Action == action) { index = i; break; }
                    if (index < 0) throw new InvalidOperationException("Training action is absent from the live shortlist.");
                    samples.Add(new(candidates.Select(candidate => EconomyFeatureEncoder.Encode(context, candidate)), index));
                }
            }
        }
        Write("examples.json", examples.Select(sample => new { sample.Target, Features = sample.CopyFeatures() }));
        var fit = RankingImitationTrainer.Continue(examples, initial.FeatureCount, initial.CopyWeights(), settings,
            progress => Console.WriteLine($"{progress.Phase} {progress.Iteration}: {progress.Value:F6}"), token);
        var repaired = new NeuralEconomyModel(initial.HiddenUnits, fit.Weights, initial.Seed);
        repaired.Save(Path.Combine(output, "model.json"));
        Write("training.json", new { fit.InitialLoss, fit.FinalLoss, Samples = examples.Count,
            TrainingMatches = dynamicCases.Length + fixedCases.Length, ValidationCasesPlayed = 0, FinalCasesPlayed = 0 });

        /// <summary>Preserves readable evidence without changing other experiment directories.</summary>
        void Write<T>(string name, T value) => TrainingJson.Write(output, name, value, json);
    }
}
