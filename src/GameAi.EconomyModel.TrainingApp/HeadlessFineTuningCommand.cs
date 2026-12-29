using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Continues frozen weights with self-replay and teacher corrections on training stress trajectories.</summary>
internal static class HeadlessFineTuningCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.CompactStrictWithEnums;
    private static readonly Lazy<EconomyHeadlessPlayerAiFactory> Factory = new(CreateFactory);

    /// <summary>Fits one fixed checkpoint without validation-based epoch selection or final-partition execution.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--config", "--model", "--counterexample", "--output");
        var configuration = JsonSerializer.Deserialize<HeadlessTrainingConfiguration>(File.ReadAllText(options["--config"]), Json)
            ?? throw new InvalidDataException("Missing configuration.");
        var partitions = configuration.Episodes();
        var initial = NeuralEconomyModel.Load(options["--model"]);
        var counterexample = NeuralEconomyModel.Load(options["--counterexample"]);
        var settings = configuration.Training;
        foreach (var model in new[] { initial, counterexample })
        {
            if (model.FeatureCount != EconomyFeatureEncoder.Count || model.HiddenUnits != settings.HiddenUnits ||
                model.Seed != settings.Seed || model.MaskUpgradeContext != settings.MaskUpgradeContext)
            {
                throw new ArgumentException("Training models must match the configured current-schema architecture, seed and mask.");
            }
        }
        if (settings.Generations != 0 || settings.CorrectionPasses != 0 || settings.BalanceActions || settings.FocusCorrections)
        {
            throw new ArgumentException("Fine-tuning uses its fixed replay/correction mixture without extra mutation or resampling modes.");
        }
        var stress = partitions.Training.Where(episode => episode.Name.StartsWith("training-Mechanoids-stress-", StringComparison.Ordinal)).ToArray();
        if (stress.Length == 0 || stress.Length == partitions.Training.Length)
        {
            throw new ArgumentException("Supply both canonical training cases and explicitly named training stress cases.");
        }
        var definitions = partitions.Training.Select(episode => episode.Faction).Distinct()
            .ToDictionary(faction => faction, faction => GameEconomyDefinitions.Capture(faction));
        string output = options["--output"];
        ExperimentDirectory.Create(output);
        File.Copy(options["--config"], Path.Combine(output, "configuration.json"));
        File.Copy(options["--model"], Path.Combine(output, "initial-model.json"));
        File.Copy(options["--counterexample"], Path.Combine(output, "counterexample-model.json"));
        Write("provenance.json", new
        {
            InitialModelSha256 = Hash(File.ReadAllBytes(options["--model"])), CounterexampleSha256 = Hash(File.ReadAllBytes(options["--counterexample"])),
            ConfigurationSha256 = Hash(File.ReadAllBytes(options["--config"])), Split = "training", ValidationCasesPlayed = 0, FinalCasesPlayed = 0,
            Runtime = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").ToDictionary(path => Path.GetFileName(path)!, path => Hash(File.ReadAllBytes(path))),
        });
        Write("episodes.json", partitions.Training);
        var replay = new List<Choice>();
        var corrections = new List<Choice>();
        var outcomes = new List<object>();
        var evaluator = new EconomyHeadlessEvaluator(Factory.Value);
        int fallbackLabels = 0;
        using (var trace = File.CreateText(Path.Combine(output, "examples.jsonl")))
        {
            foreach (var episode in partitions.Training) Record(episode, initial, "initial", stress.Contains(episode));
            foreach (var episode in stress) Record(episode, counterexample, "counterexample", true);

            /// <summary>Records detached labels while the specified frozen neural actor alone controls the match.</summary>
            void Record(EconomyHeadlessEpisode episode, NeuralEconomyModel actor, string source, bool correct)
            {
                var definition = definitions[episode.Faction];
                var teacher = new ReferenceEconomyPolicy();
                var outcome = evaluator.Evaluate(episode, definition, actor, cancellationToken: token,
                    playerFactory: setup => new EconomyHeadlessPlayerAi(setup, definition, episode, actor,
                        controller: new NeonEconomyTrainingController(setup.RandomSeed), decisionObserver: Observe));
                outcomes.Add(new { episode.Name, Source = source, Outcome = outcome });
                Write("outcomes.json", outcomes);
                if (outcome.AiFailures != 0 || outcome.Evaluation.Rejections != 0)
                {
                    throw new InvalidOperationException("Training trajectory execution failed; inspect outcomes.json.");
                }
                Console.WriteLine($"Collected {source}/{episode.Name}: replay={replay.Count}, corrections={corrections.Count}");

                /// <summary>Uses actor labels for canonical replay and legal teacher labels only for stress examples.</summary>
                void Observe(EconomyDecisionContext context, IReadOnlyList<EconomyActionCandidate> candidates, EconomyDecision decision)
                {
                    if (candidates.Count < 2) return;
                    var action = correct ? teacher.Decide(context).Actions.FirstOrDefault()?.Action : decision.Actions.FirstOrDefault()?.Action;
                    int target = -1;
                    for (int index = 0; index < candidates.Count; index++)
                    {
                        if (candidates[index].Action == action) { target = index; break; }
                    }
                    if (target < 0)
                    {
                        if (!correct) throw new InvalidOperationException("Actor decision is missing from its shortlist.");
                        // Match the reference host's legal fallback when a teacher action is filtered out.
                        target = 0;
                        fallbackLabels++;
                    }
                    var choice = new Choice(episode.Name, source, correct, context.Observation.Tick,
                        candidates.Select(candidate => EconomyFeatureEncoder.Encode(context, candidate, initial.FeatureCount)).ToArray(), target);
                    (correct ? corrections : replay).Add(choice);
                    trace.WriteLine(JsonSerializer.Serialize(choice, Json));
                }
            }
        }
        if (replay.Count == 0 || corrections.Count == 0) throw new InvalidOperationException("Both training groups need nontrivial decisions.");
        var random = new Random(settings.Seed);
        int[] replayOrder = Enumerable.Range(0, replay.Count).ToArray();
        int[] correctionOrder = Enumerable.Range(0, corrections.Count).ToArray();
        random.Shuffle(replayOrder);
        random.Shuffle(correctionOrder);
        int groups = Math.Max(corrections.Count, (replay.Count + 2) / 3);
        var samples = new List<EconomyImitationSample>(groups * 4);
        for (int group = 0; group < groups; group++)
        {
            for (int offset = 0; offset < 3; offset++) Add(replay[replayOrder[(group * 3 + offset) % replay.Count]]);
            Add(corrections[correctionOrder[group % corrections.Count]]);
        }
        int initialStressMistakes = Mistakes(initial, corrections);
        var progress = new List<EconomyTrainingProgress>();
        var fitted = EconomyImitationTrainer.Continue(initial, samples, settings, update =>
        {
            progress.Add(update);
            Write("progress.json", progress);
            Console.WriteLine($"{update.Phase} {update.Iteration}: {update.Value:F9}");
        }, token);
        fitted.Model.Save(Path.Combine(output, "model.json"));
        var reloaded = NeuralEconomyModel.Load(Path.Combine(output, "model.json"));
        if (!fitted.Model.CopyWeights().SequenceEqual(reloaded.CopyWeights()) || fitted.Model.EncoderSchema != reloaded.EncoderSchema)
        {
            throw new InvalidDataException("Saved fine-tuned checkpoint differs.");
        }
        int replayMistakes = Mistakes(reloaded, replay);
        int finalStressMistakes = Mistakes(reloaded, corrections);
        double replayAgreement = 1 - (double)replayMistakes / replay.Count;
        double reduction = initialStressMistakes == 0 ? (finalStressMistakes == 0 ? 1 : 0) : 1 - (double)finalStressMistakes / initialStressMistakes;
        Write("report.json", new
        {
            Complete = true, Rollouts = outcomes.Count, ValidationCasesPlayed = 0, FinalCasesPlayed = 0,
            InitialWeightsHash = Hash(JsonSerializer.SerializeToUtf8Bytes(initial.CopyWeights())),
            FittedWeightsHash = Hash(JsonSerializer.SerializeToUtf8Bytes(reloaded.CopyWeights())),
            ModelSha256 = Hash(File.ReadAllBytes(Path.Combine(output, "model.json"))),
            ReplayExamples = replay.Count, StressExamples = corrections.Count, FittingExamples = samples.Count,
            ReplayFittingExamples = groups * 3, StressFittingExamples = groups, FallbackTeacherLabels = fallbackLabels,
            ReplayMistakes = replayMistakes, ReplayAgreement = replayAgreement,
            InitialStressMistakes = initialStressMistakes, FinalStressMistakes = finalStressMistakes,
            StressMistakeReduction = reduction, OfflineEntryPassed = replayAgreement >= 0.99 && reduction >= 0.25,
            fitted.InitialLoss, fitted.FinalLoss, SavedWeightsMatch = true, NN1Accepted = false,
        });

        /// <summary>Copies one detached example into the fixed fitting mixture.</summary>
        void Add(Choice choice) => samples.Add(new EconomyImitationSample(choice.Features, choice.Target));

        /// <summary>Writes measured evidence into the new output directory.</summary>
        void Write<T>(string name, T value) => TrainingJson.Write(output, name, value, Json);
    }

    /// <summary>Counts disagreements against the recorded labels using the policy's stable tie break.</summary>
    private static int Mistakes(NeuralEconomyModel model, IReadOnlyList<Choice> choices) =>
        choices.Count(choice => HeadlessMutationCalibrationCommand.Rank(model, choice.Features).Selected != choice.Target);

    /// <summary>Registers one reusable isolated match factory.</summary>
    private static EconomyHeadlessPlayerAiFactory CreateFactory()
    {
        var factory = new EconomyHeadlessPlayerAiFactory(id: "neon-economy-finetuning");
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>Hashes exact input or checkpoint bytes.</summary>
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>Captures a training-only label, its actor source and detached legal candidate observations.</summary>
    private sealed record Choice(string Episode, string Source, bool Correction, long Tick, double[][] Features, int Target);
}
