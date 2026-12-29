/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Text.Json;
using System.Diagnostics;
using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Reproduces registered NN0 training cases twice with frozen defaults, recordings and no fitting.</summary>
internal static class NeonBaselineCommand
{
    /// <summary>Readable report formatting; checkpoints and observations retain their existing schemas.</summary>
    private static readonly JsonSerializerOptions Json = TrainingJson.Reports;

    /// <summary>Records the manifest before running named opening, technology, composition and feedback regressions.</summary>
    internal static void Run(string[] args, CancellationToken cancellationToken)
    {
        bool referenceEconomy = args.Length == 4 && args[3] == "--reference-economy";
        if (args.Length != 3 && !referenceEconomy || args[1] != "--output" || string.IsNullOrWhiteSpace(args[2]))
        {
            throw new ArgumentException("Use neon-baseline --output DIR [--reference-economy].");
        }

        string output = args[2];
        ExperimentDirectory.Create(output);
        var configuration = new StrategyTrainingConfiguration();
        var partitions = configuration.Episodes();
        var episodes = partitions.Training.Where(IsDiagnosticCase).ToArray();
        var definitions = episodes.Select(episode => episode.Faction).Distinct().ToDictionary(faction => faction,
            faction => GameEconomyDefinitions.Capture(faction));
        using Stream stream = typeof(NeonPlayerAi).Assembly.GetManifestResourceStream("Neon.EconomyModel")
            ?? throw new InvalidDataException("Embedded Neon economy model is missing.");
        var economy = NeuralEconomyModel.Load(stream);
        economy.Save(Path.Combine(output, "frozen-economy.json"));
        Write(output, "manifest.json", new
        {
            Format = "neon-nn0-baseline-1", Scope = "Diagnosis only; training partition, no fitting or promotion",
            Runtime = Environment.Version.ToString(), Workers = 1, configuration.ScenarioSeed,
            Policy = referenceEconomy ? "Explicit reference economy with external tasks and Neon placement" : "Default Neon strategy and embedded economy",
            Inference = MeasureInference(economy),
            DiagnosticCases = episodes,
            Partitions = new { partitions.Training, partitions.Validation, FinalTest = partitions.Test },
            Model = new { economy.FeatureCount, economy.HiddenUnits, economy.ParameterCount },
        });
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed), id: "neon-nn0-baseline");
        PlayerAiCatalog.Register(factory);
        var evaluator = new StrategyHeadlessEvaluator(factory, economy);
        var control = new EconomyHeadlessEvaluator(factory);
        var results = new List<object>();
        foreach (var episode in episodes)
        {
            var runs = new List<EconomyHeadlessEvaluation>();
            var issues = new List<IReadOnlyList<StrategyExecutionIssue>>();
            for (int repeat = 1; repeat <= 2; repeat++)
            {
                var feedback = new List<StrategyExecutionIssue>();
                using var recording = new NeonBaselineRecording(Path.Combine(output, episode.Name, $"run-{repeat}"));
                var result = referenceEconomy
                    ? control.Evaluate(episode, definitions[episode.Faction], cancellationToken: cancellationToken,
                        captureTimeline: true, observer: recording)
                    : evaluator.Evaluate(episode, definitions[episode.Faction], cancellationToken: cancellationToken,
                        captureTimeline: true, executionIssues: feedback, observer: recording);
                recording.Complete();
                runs.Add(result);
                issues.Add(feedback);
                Console.WriteLine($"{episode.Name} #{repeat}: income={result.Evaluation.Income}, issues={result.Evaluation.Rejections}, hash={result.StateHash:X16}");
            }

            string first = Path.Combine(output, episode.Name, "run-1");
            string second = Path.Combine(output, episode.Name, "run-2");
            bool identical = JsonSerializer.Serialize(runs[0] with { Seconds = 0 }, Json) ==
                JsonSerializer.Serialize(runs[1] with { Seconds = 0 }, Json);
            bool commandsMatch = SelectLines(first, "events.jsonl", "command").SequenceEqual(SelectLines(second, "events.jsonl", "command"));
            bool statesMatch = StateHashes(first).SequenceEqual(StateHashes(second));
            results.Add(new { episode.Name, Runs = runs, Issues = issues, OutcomesMatch = identical, CommandsMatch = commandsMatch, StateHashesMatch = statesMatch });
            Write(output, "report.json", new { Complete = false, Results = results });
            if (!identical || !commandsMatch || !statesMatch)
            {
                throw new InvalidOperationException($"Baseline replay differs: {episode.Name}");
            }
        }

        Write(output, "report.json", new { Complete = true, Promoted = false, Results = results });
    }

    /// <summary>Uses only the prespecified training cases; final-test outcomes remain untouched.</summary>
    private static bool IsDiagnosticCase(EconomyHeadlessEpisode episode) => episode.Category == "opening" ||
        episode.Faction is GameSpriteFaction.Remnants or GameSpriteFaction.Ashborn && episode.Category is "technology" or "mixed-army" ||
        episode.Faction == GameSpriteFaction.Mechanoids && episode.Category is "growth" or "replacement" or "recovery";

    /// <summary>Measures pure frozen-weight scoring separately from incompatible live policy preparation.</summary>
    private static object MeasureInference(NeuralEconomyModel model)
    {
        var features = new double[model.FeatureCount];
        for (int warmup = 0; warmup < 100; warmup++)
        {
            model.Score(features);
        }

        var samples = new double[1000];
        double checksum = 0;
        for (int index = 0; index < samples.Length; index++)
        {
            long start = Stopwatch.GetTimestamp();
            checksum += model.Score(features);
            samples[index] = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }

        Array.Sort(samples);
        return new
        {
            Scope = "One candidate, zero feature vector, 100 warmups; excludes observation, encoding, candidate generation and live catalog validation",
            Samples = samples.Length, P50Microseconds = samples[499], P95Microseconds = samples[949],
            P99Microseconds = samples[989], MaxMicroseconds = samples[^1], Checksum = checksum,
        };
    }

    /// <summary>Reads authoritative command events independently of variable timing and diagnostic output.</summary>
    private static IEnumerable<string> SelectLines(string directory, string file, string type) =>
        File.ReadLines(Path.Combine(directory, file)).Where(line =>
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.GetProperty("type").GetString() == type;
        });

    /// <summary>Compares every sampled state hash, rather than just the final state.</summary>
    private static IEnumerable<string> StateHashes(string directory) => File.ReadLines(Path.Combine(directory, "timeseries.jsonl")).Select(line =>
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        return $"{root.GetProperty("tick")}:{root.GetProperty("stateHash")}";
    });

    /// <summary>Preserves readable manifests and partial evidence even when a later case fails.</summary>
    private static void Write<T>(string output, string name, T value) =>
        TrainingJson.Write(output, name, value, Json);
}
