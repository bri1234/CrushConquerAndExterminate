using System.Diagnostics;
using System.Text.Json;
using GameAi.EconomyModel;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Console training and held-out comparison without a graphics device or external ML runtime.</summary>
internal static class Program
{
    private static readonly JsonSerializerOptions Json = TrainingJson.Strict;

    /// <summary>Runs train/evaluate with explicit artifacts and Ctrl+C cancellation.</summary>
    private static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "help")
        {
            TrainingCommand.WriteHelp(Console.Out);
            return 0;
        }
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; cancellation.Cancel(); };
        try
        {
            TrainingCommand.Execute(args, cancellation.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Cancelled. Any completed checkpoint remains available.");
            return 130;
        }
        catch (AggregateException exception) when (exception.Flatten().InnerExceptions.All(IsRecoverable))
        {
            foreach (string message in exception.Flatten().InnerExceptions.Select(error => error.Message).Distinct())
            {
                Console.Error.WriteLine(message);
            }
            return 1;
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    /// <summary>Identifies expected input, artifact and evaluation errors for concise console reporting.</summary>
    private static bool IsRecoverable(Exception exception) =>
        exception is ArgumentException or IOException or JsonException or InvalidOperationException or InvalidDataException;

    /// <summary>Parses strict options, trains if requested, then compares all policies on identical episodes.</summary>
    internal static void Run(string[] args, CancellationToken cancellationToken)
    {
        if (args.Length == 0 || args[0] is not ("train" or "evaluate"))
        {
            throw new ArgumentException("Use train/evaluate followed by --name value pairs; see --help.");
        }
        var options = TrainingArguments.Parse(args, ["--output", "--config", "--model"]);
        if (!options.TryGetValue("--output", out string? output) ||
            (args[0] == "evaluate") != options.ContainsKey("--model"))
        {
            throw new ArgumentException("--output is required; --model is required only for evaluate.");
        }
        string configPath = options.GetValueOrDefault("--config") ?? Path.Combine(AppContext.BaseDirectory, "Configuration", "default.json");
        var configuration = JsonSerializer.Deserialize<TrainingConfiguration>(File.ReadAllText(configPath), Json)
            ?? throw new InvalidDataException("Missing configuration.");
        var episodes = configuration.Episodes();
        ExperimentDirectory.Create(output);
        Write(output, "configuration.json", configuration);
        Write(output, "episodes.json", episodes.Training.Concat(episodes.Evaluation).Select(episode => new
        {
            episode.Name, episode.Scenario,
            Goals = episode.Demand.Goals.Cast<EconomyUnitGoal>().ToArray(),
            episode.Constraints.ResourceReserve, AllowedSources = episode.Constraints.AllowedExpansionSourceIds.Order().ToArray(),
        }));

        var timer = Stopwatch.StartNew();
        EconomyNetworkTrainingResult? training = null;
        NeuralEconomyModel model;
        if (args[0] == "train")
        {
            Console.WriteLine($"Training on {episodes.Training.Length} episodes; reserving {episodes.Evaluation.Length} held-out episodes.");
            training = EconomyNetworkTrainer.Train(episodes.Training, configuration.Training,
                update => Console.WriteLine($"{update.Phase} {update.Iteration}: {update.Value:F6}"),
                checkpoint => SaveCheckpoint(checkpoint, output), cancellationToken);
            model = training.Model;
            training.ImitationModel.Save(Path.Combine(output, "imitation.json"));
            Write(output, "training.json", new { training.Samples, training.InitialLoss, training.FinalLoss, training.TrainingFitness, training.Progress });
        }
        else
        {
            model = NeuralEconomyModel.Load(options["--model"]);
        }
        double trainingSeconds = training is null ? 0 : timer.Elapsed.TotalSeconds;
        SaveCheckpoint(model, output);
        var rows = new List<Comparison>();
        foreach (var episode in episodes.Training.Concat(episodes.Evaluation))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = EconomyPolicyEvaluator.Evaluate(episode, new ReferenceEconomyPolicy(), cancellationToken);
            var neural = EconomyPolicyEvaluator.Evaluate(episode, new NeuralEconomyPolicy(model), cancellationToken);
            var imitation = training is null ? null : EconomyPolicyEvaluator.Evaluate(episode, new NeuralEconomyPolicy(training.ImitationModel), cancellationToken);
            rows.Add(new(episode.Name, episode.Name.StartsWith("held-out-", StringComparison.Ordinal), reference, neural, imitation));
            Console.WriteLine($"{episode.Name}: reference={reference.Fitness:F4}, neural={neural.Fitness:F4}, fulfillment={neural.Fulfillment:P1}");
        }
        var heldOut = rows.Where(row => row.HeldOut).ToArray();
        var benchmark = Benchmark(model, episodes.Evaluation[0]);
        Write(output, "report.json", new
        {
            Format = "economy-comparison-1", Model = NeuralEconomyModel.Schema, Encoder = model.EncoderSchema,
            Candidates = EconomyActionCandidates.Schema, model.ParameterCount, model.HiddenUnits,
            Fitness = "0.6 * final fulfillment + 0.35 * time-mean fulfillment + 0.05 * min(1, income / initial resources)",
            Runtime = Environment.Version.ToString(), ProcessorCount = Environment.ProcessorCount,
            TrainingSeconds = trainingSeconds, TotalSeconds = timer.Elapsed.TotalSeconds, Inference = benchmark,
            HeldOutReference = heldOut.Average(row => row.Reference.Fitness), HeldOutNeural = heldOut.Average(row => row.Neural.Fitness),
            Episodes = rows,
        });
        Console.WriteLine($"Held-out mean: reference={heldOut.Average(row => row.Reference.Fitness):F4}, neural={heldOut.Average(row => row.Neural.Fitness):F4}");
        Console.WriteLine($"Saved model and report to {Path.GetFullPath(output)}");
    }

    /// <summary>Replaces a completed checkpoint atomically on the same filesystem.</summary>
    private static void SaveCheckpoint(NeuralEconomyModel model, string output)
    {
        string temporary = Path.Combine(output, "checkpoint.tmp");
        model.Save(temporary);
        File.Move(temporary, Path.Combine(output, "model.json"), overwrite: true);
    }

    /// <summary>Measures a warmed-up complete decision, including shortlist generation and encoding, on one initial context.</summary>
    private static object Benchmark(NeuralEconomyModel model, EconomyLearningEpisode episode)
    {
        var environment = new EconomyTrainingEnvironment(episode.Definitions);
        environment.Reset(episode.Scenario, episode.Demand, episode.Constraints);
        var policy = new NeuralEconomyPolicy(model);
        for (int i = 0; i < 100; i++)
        {
            policy.Decide(environment.Current);
        }
        var timer = Stopwatch.StartNew();
        const int decisions = 1000;
        for (int i = 0; i < decisions; i++)
        {
            policy.Decide(environment.Current);
        }
        return new { Decisions = decisions, MicrosecondsPerDecision = timer.Elapsed.TotalMilliseconds * 1000 / decisions,
            Candidates = EconomyActionCandidates.Create(environment.Current).Count, Scope = "Repeated initial context, complete decision, warm process" };
    }

    /// <summary>Writes readable independent run artifacts.</summary>
    private static void Write<T>(string output, string name, T value) => TrainingJson.Write(output, name, value, Json);

    /// <summary>Identical-episode measurements; held-out rows never participate in fitting or weight selection.</summary>
    private sealed record Comparison(string Episode, bool HeldOut, EconomyPolicyEvaluation Reference,
        EconomyPolicyEvaluation Neural, EconomyPolicyEvaluation? Imitation);
}
