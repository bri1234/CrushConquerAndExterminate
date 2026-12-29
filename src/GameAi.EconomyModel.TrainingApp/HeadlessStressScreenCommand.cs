using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Measures a fixed training-only stress grid before choosing any augmented training cases.</summary>
internal static class HeadlessStressScreenCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.StrictWithEnums;
    private static readonly Lazy<EconomyHeadlessPlayerAiFactory> Factory = new(CreateFactory);

    /// <summary>Plays eight training stress cases with the reference and each supplied frozen model.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--config", "--models", "--output");
        var configuration = JsonSerializer.Deserialize<HeadlessTrainingConfiguration>(File.ReadAllText(options["--config"]), Json)
            ?? throw new InvalidDataException("Missing configuration.");
        var partitions = configuration.Episodes();
        var episodes = MechanoidsStressCurriculum.Create(configuration);
        var definition = GameEconomyDefinitions.Capture(episodes[0].Faction);
        var paths = Directory.GetFiles(options["--models"], "*.json").Order().ToArray();
        if (paths.Length == 0) throw new ArgumentException("At least one model is required.");
        var models = paths.ToDictionary(path => Path.GetFileNameWithoutExtension(path), NeuralEconomyModel.Load);
        string output = options["--output"];
        ExperimentDirectory.Create(output);
        Write("provenance.json", new
        {
            ModelsSha256 = paths.ToDictionary(path => Path.GetFileName(path)!, path => Hash(File.ReadAllBytes(path))),
            ConfigurationSha256 = Hash(File.ReadAllBytes(options["--config"])), Split = "training", FinalCasesPlayed = 0,
            Runtime = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").ToDictionary(path => Path.GetFileName(path)!, path => Hash(File.ReadAllBytes(path))),
        });
        Write("stress-episodes.json", episodes);
        Write("base-configuration.json", configuration with
        {
            TrainingEpisodes = partitions.Training, ValidationEpisodes = partitions.Validation, TestEpisodes = partitions.Evaluation,
        });
        var evaluator = new EconomyHeadlessEvaluator(Factory.Value);
        var reference = Evaluate(null);
        Write("reference.json", reference);
        Parallel.ForEach(models, new ParallelOptions { MaxDegreeOfParallelism = configuration.Training.Workers, CancellationToken = token }, pair =>
        {
            var outcomes = Evaluate(pair.Value);
            var cases = episodes.Select((episode, index) => new
            {
                episode.Name, episode.Category,
                FitnessDifference = outcomes[index].Evaluation.Fitness - reference[index].Evaluation.Fitness,
                Issues = HeadlessRecoveryAcceptance.CaseIssues(episode, reference[index], outcomes[index]),
                ReferenceIssues = HeadlessRecoveryAcceptance.CaseIssues(episode, reference[index], reference[index]),
                Outcome = outcomes[index],
            }).ToArray();
            Write(pair.Key + ".json", cases);
            Console.WriteLine($"Screened {pair.Key}: {cases.Count(item => item.Issues.Count > 0)} failing cases.");
        });
        Write("report.json", new
        {
            Complete = true, Split = "training", Rollouts = episodes.Length * (models.Count + 1),
            ValidationCasesPlayed = 0, FinalCasesPlayed = 0, Models = models.Keys.Order().ToArray(),
        });

        /// <summary>Executes only the fixed training stress cases with an isolated actor per match.</summary>
        EconomyHeadlessEvaluation[] Evaluate(NeuralEconomyModel? model) => episodes.Select(episode =>
            evaluator.Evaluate(episode, definition, model, cancellationToken: token)).ToArray();

        /// <summary>Writes detached screening evidence to the new output directory.</summary>
        void Write<T>(string name, T value) => TrainingJson.Write(output, name, value, Json);
    }

    /// <summary>Registers one reusable Neon controller factory.</summary>
    private static EconomyHeadlessPlayerAiFactory CreateFactory()
    {
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed), "neon-economy-stress-screen");
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>Hashes exact configuration, model or runtime bytes.</summary>
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
