using System.Text.Json;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Uses a remaining registered budget for one on-policy correction pass, without playing final cases.</summary>
internal static class StrategyCorrectionCommand
{
    /// <summary>Fits matched-observation rankings and records separate functional validation before packaging.</summary>
    internal static void Run(string[] args, CancellationToken cancellationToken)
    {
        var options = TrainingArguments.ParseRequired(args, "--config", "--model", "--economy-model", "--previous-run", "--output");
        var json = TrainingJson.Strict;
        var config = JsonSerializer.Deserialize<StrategyTrainingConfiguration>(File.ReadAllText(options["--config"]), json)!;
        var partitions = config.Episodes();
        using var previous = JsonDocument.Parse(File.ReadAllText(Path.Combine(options["--previous-run"], "budget.json")));
        int used = previous.RootElement.GetProperty("Matches").GetInt32();
        double seconds = previous.RootElement.GetProperty("Seconds").GetDouble();
        int remaining = config.MaximumTrainingMatches - used;
        var validation = partitions.Validation.Where(episode => episode.Category is "opening" or "mixed-army" or "technology" or "recovery").ToArray();
        if (partitions.Training.Length + validation.Length > remaining)
            throw new ArgumentException("Correction would exceed the original cumulative rollout budget.");
        var initial = NeuralStrategyModel.Load(options["--model"]);
        var economy = NeuralEconomyModel.Load(options["--economy-model"]);
        string output = options["--output"];
        ExperimentDirectory.Create(output);
        var settings = config.Training with { Seed = initial.Seed, HiddenUnits = initial.HiddenUnits,
            Epochs = 120, LearningRate = 0.02, Generations = 0 };
        Write("registration.json", new { Training = partitions.Training, Validation = validation, FinalTest = partitions.Test,
            Settings = settings, PreviousMatches = used, RemainingMatches = remaining,
            PreviousSeconds = seconds, CorrectionWeight = 4, MaximumSamplesPerKind = 256,
            FinalCasesPlayed = 0 });
        File.Copy(options["--config"], Path.Combine(output, "configuration.json"));
        var factory = new EconomyHeadlessPlayerAiFactory(id: "neon-strategy-correction");
        PlayerAiCatalog.Register(factory);
        var evaluator = new EconomyHeadlessEvaluator(factory);
        var corrections = new List<RankingImitationSample>();
        var outcomes = new List<object>();
        using var budget = new StrategyTrainingBudget(remaining, checked((int)Math.Max(1, config.MaximumTrainingSeconds - seconds)), cancellationToken);
        bool complete = false;
        try
        {
            foreach (var episode in partitions.Training)
            {
                budget.StartMatch();
                var definitions = GameEconomyDefinitions.Capture(episode.Faction);
                var result = evaluator.Evaluate(episode, definitions, cancellationToken: budget.Token,
                    playerFactory: setup => new StrategyHeadlessPlayerAi(setup, definitions, episode.DecisionIntervalTicks,
                        economy, initial, null) { Corrections = corrections });
                outcomes.Add(new { episode.Name, Result = result });
                Write("trajectories.json", outcomes);
            }
            var originals = JsonSerializer.Deserialize<Example[]>(File.ReadAllText(Path.Combine(options["--previous-run"], "demonstrations.json")), json)!;
            var samples = originals.Select(example => new RankingImitationSample(example.Features, example.Target)).ToList();
            for (int repeat = 0; repeat < 4; repeat++) samples.AddRange(corrections);
            var balanced = StrategyDemonstrations.Balance(samples, 256, settings.Seed);
            var fit = RankingImitationTrainer.Continue(balanced, StrategyCandidateEncoder.Count, initial.CopyWeights(), settings,
                update => Console.WriteLine($"{update.Phase} {update.Iteration}: {update.Value:F6}"), budget.Token);
            var model = new NeuralStrategyModel(initial.HiddenUnits, fit.Weights, initial.Seed);
            model.Save(Path.Combine(output, "model.json"));
            Write("training.json", new { fit.InitialLoss, fit.FinalLoss, Corrections = corrections.Count,
                Samples = balanced.Count, Strategies = StrategyDemonstrations.Describe(samples, balanced, model) });
            var results = new List<object>();
            bool passed = true;
            var strategyEvaluator = new StrategyHeadlessEvaluator(factory, economy);
            foreach (var episode in validation)
            {
                budget.StartMatch();
                var definitions = GameEconomyDefinitions.Capture(episode.Faction);
                var decisions = new List<StrategyDecisionSample>();
                var result = strategyEvaluator.Evaluate(episode, definitions, model, cancellationToken: budget.Token,
                    captureTimeline: true, decisions: decisions);
                bool valid = result.AiFailures == 0 && result.Evaluation.Rejections == 0 && result.FirstIncomeTick is not null;
                if (episode.Category == "mixed-army") valid &= result.FinalGoalProgress.GetValueOrDefault("Units:InfantryType2") > 0 &&
                    result.FinalGoalProgress.GetValueOrDefault("Units:VehicleType1") > 0;
                if (episode.Category == "technology") valid &= result.FinalGoalProgress.GetValueOrDefault("Upgrade:InfantryFactory") > 0;
                if (episode.Category == "recovery") valid &= result.LossesApplied == 1 && result.LossResults.Count == 1 &&
                    result.LossResults[0].ReplacementTick is not null && result.LossResults[0].IncomeAfterReplacement > 0;
                passed &= valid;
                results.Add(new { episode.Name, Passed = valid, Result = result, Decisions = decisions });
                Write("validation.json", new { Passed = passed, Results = results });
                Console.WriteLine($"{episode.Name}: functional={valid}");
            }
            complete = true;
            Write("selection.json", new { AcceptedOnValidation = passed, FinalCasesPlayed = 0 });
        }
        finally
        {
            Write("budget.json", new { Matches = used + budget.Matches, Seconds = seconds + budget.Seconds,
                config.MaximumTrainingMatches, config.MaximumTrainingSeconds, Completed = complete });
        }

        /// <summary>Writes independent evidence files without modifying the initial experiment.</summary>
        void Write<T>(string name, T value) => TrainingJson.Write(output, name, value, json);
    }

    /// <summary>Reads detached original fitting features, without accessing any final trajectories.</summary>
    private sealed record Example(int Target, double[][] Features);
}
