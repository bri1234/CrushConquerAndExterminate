using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Audits commands, sampled states and saved outcomes of prespecified economic recovery cases.</summary>
internal static class NeonEconomyReplayCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.ReportsWithEnums;

    /// <summary>Replays depletion and research recovery for every seed without fitting or selecting weights.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--experiment", "--output");
        string input = Path.GetFullPath(options["--experiment"]);
        string output = Path.GetFullPath(options["--output"]);
        ExperimentDirectory.EnsureAvailable(output);
        using var hashes = JsonDocument.Parse(File.ReadAllText(Path.Combine(input, "runtime-sha256.json")));
        foreach (string name in new[] { "GameCoreLib.dll", "GameAi.EconomyModel.dll", "GameAi.EconomyModel.Game.dll",
            "GameAi.AiBotNeon.dll", "GameAi.BuildingPlacement.dll", "GameAi.TerrainAnalysis.dll" })
        {
            string actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, name))));
            if (!actual.Equals(hashes.RootElement.GetProperty(name).GetString(), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Replay requires the experiment's frozen dependency: {name}");
            }
        }
        ExperimentDirectory.Create(output);
        using var experiment = JsonDocument.Parse(File.ReadAllText(Path.Combine(input, "experiment.json")));
        using var summary = JsonDocument.Parse(File.ReadAllText(Path.Combine(input, "summary.json")));
        if (!summary.RootElement.GetProperty("Complete").GetBoolean())
        {
            throw new InvalidDataException("Finish every prescribed training seed before the replay audit.");
        }
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(input, "episodes.json")));
        var episodes = manifest.RootElement.EnumerateArray().Where(row => row.GetProperty("Split").GetString() == "final-test")
            .Select(row => row.GetProperty("Episode").Deserialize<EconomyHeadlessEpisode>(Json)
                ?? throw new InvalidDataException("Missing replay episode."))
            .Where(episode => episode.Category is "depletion" or "research-recovery").ToArray();
        if (episodes.Length != 6 || episodes.Select(episode => episode.Faction).Distinct().Count() != 3)
        {
            throw new InvalidDataException("The six registered recovery cases are required.");
        }
        var factory = new EconomyHeadlessPlayerAiFactory(setup => new NeonEconomyTrainingController(setup.RandomSeed));
        PlayerAiCatalog.Register(factory);
        var evaluator = new EconomyHeadlessEvaluator(factory);
        var rows = new List<object>();
        foreach (var seed in experiment.RootElement.GetProperty("Seeds").EnumerateArray())
        {
            string directory = Path.Combine(input, $"seed-{seed.GetInt32()}");
            string modelPath = Path.Combine(directory, "model.json");
            string expectedHash = summary.RootElement.GetProperty("Runs").EnumerateArray()
                .Single(run => run.GetProperty("Seed").GetInt32() == seed.GetInt32()).GetProperty("ModelSha256").GetString()!;
            string modelHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(modelPath)));
            if (!modelHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The experiment checkpoint changed after assessment.");
            }
            var model = NeuralEconomyModel.Load(modelPath);
            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "report.json")));
            foreach (var episode in episodes)
            {
                var expected = report.RootElement.GetProperty("Episodes").EnumerateArray()
                    .Single(row => row.GetProperty("Episode").GetString() == episode.Name).GetProperty("Neural");
                var paths = Enumerable.Range(1, 2).Select(repeat => Path.Combine(output, $"seed-{seed.GetInt32()}", episode.Name, $"run-{repeat}")).ToArray();
                foreach (string path in paths)
                {
                    using var recording = new NeonBaselineRecording(path);
                    var result = evaluator.Evaluate(episode, GameEconomyDefinitions.Capture(episode.Faction),
                        model, cancellationToken: token, captureTimeline: true, observer: recording);
                    recording.Complete();
                    var before = JsonNode.Parse(expected.GetRawText())!.AsObject();
                    before.Remove("Seconds");
                    var after = JsonSerializer.SerializeToNode(result, Json)!.AsObject();
                    after.Remove("Seconds");
                    if (!JsonNode.DeepEquals(before, after))
                    {
                        throw new InvalidOperationException($"Replay changed saved outcomes: {episode.Name}");
                    }
                }
                bool commands = ReadValues(paths[0], "events.jsonl", commands: true).SequenceEqual(ReadValues(paths[1], "events.jsonl", commands: true));
                bool states = ReadValues(paths[0], "timeseries.jsonl", commands: false).SequenceEqual(ReadValues(paths[1], "timeseries.jsonl", commands: false));
                rows.Add(new { Seed = seed.GetInt32(), episode.Name, SavedOutcomesMatch = true, CommandsMatch = commands, SampledStatesMatch = states });
                TrainingJson.Write(output, "report.json", new { Complete = false, Results = rows }, Json);
                if (!commands || !states)
                {
                    throw new InvalidOperationException($"Command or sampled-state trace differs: {episode.Name}");
                }
                Console.WriteLine($"{seed.GetInt32()} {episode.Name}: saved outcomes, commands and sampled states match.");
            }
        }
        TrainingJson.Write(output, "report.json", new { Complete = true, Results = rows }, Json);
    }

    /// <summary>Reads authoritative commands or sampled state identities, excluding variable diagnostic timings.</summary>
    private static IEnumerable<string> ReadValues(string directory, string file, bool commands)
    {
        foreach (string line in File.ReadLines(Path.Combine(directory, file)))
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (commands)
            {
                if (root.GetProperty("type").GetString() == "command")
                {
                    yield return line;
                }
            }
            else
            {
                yield return $"{root.GetProperty("tick")}:{root.GetProperty("stateHash")}";
            }
        }
    }
}
