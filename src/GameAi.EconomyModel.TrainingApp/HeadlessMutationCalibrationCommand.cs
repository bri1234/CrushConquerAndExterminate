using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Measures ranking margins and seeded mutations on frozen training trajectories only.</summary>
internal static class HeadlessMutationCalibrationCommand
{
    private static readonly double[] Scales = [0.01, 0.04, 0.08, 0.16, 0.32, 0.64];
    private static readonly JsonSerializerOptions Json = TrainingJson.CompactStrictWithEnums;
    private static readonly Lazy<EconomyHeadlessPlayerAiFactory> Factory = new(CreateFactory);

    /// <summary>Collects training choices once and probes four identical Gaussian directions at each fixed scale.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--config", "--model", "--output");
        var configuration = JsonSerializer.Deserialize<HeadlessTrainingConfiguration>(File.ReadAllText(options["--config"]), Json)
            ?? throw new InvalidDataException("Missing configuration.");
        var episodes = configuration.Episodes().Training;
        var initial = NeuralEconomyModel.Load(options["--model"]);
        if (initial.FeatureCount != EconomyFeatureEncoder.Count || initial.Seed != configuration.Training.Seed ||
            initial.HiddenUnits != configuration.Training.HiddenUnits || initial.MaskUpgradeContext != configuration.Training.MaskUpgradeContext)
        {
            throw new ArgumentException("Checkpoint architecture and seed must match the configuration.");
        }
        var definitions = episodes.Select(episode => episode.Faction).Distinct()
            .ToDictionary(faction => faction, faction => GameEconomyDefinitions.Capture(faction));
        string output = options["--output"];
        ExperimentDirectory.Create(output);
        Write("provenance.json", new
        {
            ModelSha256 = Hash(File.ReadAllBytes(options["--model"])), ConfigurationSha256 = Hash(File.ReadAllBytes(options["--config"])),
            Split = "training", ValidationCasesPlayed = 0, FinalCasesPlayed = 0,
            Runtime = Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
                .ToDictionary(path => Path.GetFileName(path)!, path => Hash(File.ReadAllBytes(path))),
        });
        Write("episodes.json", episodes);
        var choices = new List<Choice>();
        var outcomes = new List<EconomyHeadlessEvaluation>();
        var evaluator = new EconomyHeadlessEvaluator(Factory.Value);
        using (var trace = File.CreateText(Path.Combine(output, "decisions.jsonl")))
        {
            foreach (var episode in episodes)
            {
                var definition = definitions[episode.Faction];
                var outcome = evaluator.Evaluate(episode, definition, initial, cancellationToken: token,
                    playerFactory: setup => new EconomyHeadlessPlayerAi(setup, definition, episode, initial,
                        controller: new NeonEconomyTrainingController(setup.RandomSeed), decisionObserver: Observe));
                outcomes.Add(outcome);
                Write("outcomes.json", outcomes);
                Console.WriteLine($"Captured {episode.Name}: {choices.Count} choices total.");

                /// <summary>Records actual permitted candidate vectors without altering the live actor's decision.</summary>
                void Observe(EconomyDecisionContext context, IReadOnlyList<EconomyActionCandidate> candidates, EconomyDecision decision)
                {
                    double[][] features = candidates.Select(candidate => EconomyFeatureEncoder.Encode(context, candidate, initial.FeatureCount)).ToArray();
                    var ranking = Rank(initial, features);
                    if (!Equals(candidates[ranking.Selected].Action, decision.Actions.FirstOrDefault()?.Action))
                    {
                        throw new InvalidOperationException("Recorded ranking disagrees with the live actor.");
                    }
                    var choice = new Choice(episode.Name, context.Observation.Tick, features, ranking.Selected, ranking.Margin);
                    choices.Add(choice);
                    trace.WriteLine(JsonSerializer.Serialize(choice, Json));
                }
            }
        }
        var multi = choices.Where(choice => choice.Features.Length > 1).ToArray();
        var margins = multi.Select(choice => choice.Margin!.Value).Order().ToArray();
        var probes = new ConcurrentBag<object>();
        var summaries = new List<object>();
        foreach (double scale in Scales)
        {
            var changes = new ConcurrentBag<int>();
            var settings = configuration.Training with { Generations = 1, Population = 4, MutationScale = scale };
            EconomyNetworkOptimizer.Optimize(initial, settings, (model, cancellation) =>
            {
                if (ReferenceEquals(model, initial)) return 0;
                int changed = 0;
                var perEpisode = new Dictionary<string, int>();
                foreach (var choice in multi)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (Rank(model, choice.Features).Selected == choice.Selected) continue;
                    changed++;
                    perEpisode[choice.Episode] = perEpisode.GetValueOrDefault(choice.Episode) + 1;
                }
                changes.Add(changed);
                probes.Add(new { Scale = scale, WeightsHash = Hash(JsonSerializer.SerializeToUtf8Bytes(model.CopyWeights())),
                    ChangedChoices = changed, EligibleChoices = multi.Length, ChangedByEpisode = perEpisode });
                // No outcome or selection signal: every direction starts from the unchanged initial model.
                return 0;
            }, cancellationToken: token);
            int total = changes.Sum();
            double rate = multi.Length == 0 ? 0 : (double)total / (multi.Length * 4);
            summaries.Add(new { Scale = scale, ChangedChoices = total, EligibleChoices = multi.Length * 4, ChangedChoiceRate = rate });
            Console.WriteLine($"Scale {scale}: changed choice rate {rate:F6}");
        }
        Write("report.json", new
        {
            Complete = true, Seed = initial.Seed, Split = "training", Rollouts = outcomes.Count,
            ValidationCasesPlayed = 0, FinalCasesPlayed = 0, Choices = choices.Count, EligibleChoices = multi.Length,
            MarginMinimum = Quantile(margins, 0), MarginP10 = Quantile(margins, 0.1),
            MarginMedian = Quantile(margins, 0.5), MarginP90 = Quantile(margins, 0.9), MarginMaximum = Quantile(margins, 1),
            ZeroMargins = margins.Count(margin => margin == 0), Scales = summaries, Probes = probes.ToArray(),
            ExecutionFailures = outcomes.Sum(outcome => outcome.AiFailures + outcome.Evaluation.Rejections),
        });

        /// <summary>Persists measured evidence in the new output directory.</summary>
        void Write<T>(string name, T value) => TrainingJson.Write(output, name, value, Json);
    }

    /// <summary>Uses the policy's stable candidate-order tie break and returns the top-two score gap.</summary>
    internal static (int Selected, double? Margin) Rank(NeuralEconomyModel model, IReadOnlyList<double[]> features)
    {
        if (features.Count == 0) throw new ArgumentException("At least one candidate is required.", nameof(features));
        int selected = 0;
        double best = double.NegativeInfinity;
        double second = double.NegativeInfinity;
        for (int index = 0; index < features.Count; index++)
        {
            double score = model.Score(features[index]);
            if (score > best)
            {
                second = best;
                best = score;
                selected = index;
            }
            else if (score > second) second = score;
        }
        return (selected, features.Count > 1 ? best - second : null);
    }

    /// <summary>Returns a nearest-lower-rank quantile, or null when no actual choice was available.</summary>
    private static double? Quantile(double[] sorted, double fraction) => sorted.Length == 0 ? null : sorted[(int)((sorted.Length - 1) * fraction)];

    /// <summary>Registers an isolated factory once for repeated command invocations.</summary>
    private static EconomyHeadlessPlayerAiFactory CreateFactory()
    {
        var factory = new EconomyHeadlessPlayerAiFactory(id: "neon-economy-calibration");
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>Hashes exact evidence bytes.</summary>
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>Captures a frozen training observation and its actual ranking without teacher labels.</summary>
    private sealed record Choice(string Episode, long Tick, double[][] Features, int Selected, double? Margin);
}
