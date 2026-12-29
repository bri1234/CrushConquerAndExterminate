using System.Text.Json;
using System.Security.Cryptography;
using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Measures offline early-decision interventions exclusively on development episodes.</summary>
internal static class NeonEconomyInterventionCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.ReportsWithEnums;

    /// <summary>Compares unmodified play, a single teacher action and bounded teacher prefixes.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--experiment", "--model", "--output");
        string output = options["--output"];
        ExperimentDirectory.EnsureAvailable(output);
        var model = NeuralEconomyModel.Load(options["--model"]);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(options["--experiment"], "episodes.json")));
        var episodes = manifest.RootElement.EnumerateArray()
            .Where(row => row.GetProperty("Split").GetString() is "training" or "validation")
            .Select(row => row.GetProperty("Episode").Deserialize<EconomyHeadlessEpisode>(Json)
                ?? throw new InvalidDataException("Missing development episode."))
            .Where(episode => episode.Category == "saving-urgent" && episode.Faction == GameCoreLib.SpriteFiles.GameSpriteFaction.Mechanoids).ToArray();
        if (episodes.Length != 2) throw new InvalidDataException("Expected two Mechanoids development cases.");
        var definitions = GameEconomyDefinitions.Capture(episodes[0].Faction);
        ExperimentDirectory.Create(output);
        TrainingJson.Write(output, "provenance.json", new
        {
            ModelSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(options["--model"]))),
            FinalCasesPlayed = 0,
            Runtime = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").ToDictionary(path => Path.GetFileName(path)!,
                path => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))),
        }, Json);
        var factory = new EconomyHeadlessPlayerAiFactory();
        PlayerAiCatalog.Register(factory);
        var evaluator = new EconomyHeadlessEvaluator(factory);
        var reports = new List<object>();
        foreach (var episode in episodes)
        {
            foreach (string variant in new[] { "reference", "neural", "identity", "first", "prefix-6000", "prefix-10000", "prefix-15000" })
            {
                var changes = new List<object>();
                var teacher = new ReferenceEconomyPolicy();
                int interventions = 0;
                double? incomeAtUrgency = null;
                long? resourcesAtUrgency = null;
                var actor = variant == "reference" ? null : model;
                var result = evaluator.Evaluate(episode, definitions, actor, cancellationToken: token,
                    playerFactory: setup => new EconomyHeadlessPlayerAi(setup, definitions, episode, actor,
                        controller: new NeonEconomyTrainingController(setup.RandomSeed),
                        decisionObserver: (context, candidates, decision) =>
                        {
                            if (context.Observation.Tick == 15000)
                            {
                                incomeAtUrgency = context.Observation.Metrics.IncomePerSecond;
                                resourcesAtUrgency = context.SpendableResources;
                            }
                        }, intervention: variant is "reference" or "neural" ? null : Intervene));
                reports.Add(new { episode.Name, Variant = variant, Interventions = interventions, Changes = changes,
                    IncomeAtUrgency = incomeAtUrgency, ResourcesAtUrgency = resourcesAtUrgency, Result = result });
                TrainingJson.Write(output, "report.json", reports, Json);
                Console.WriteLine($"{episode.Name}/{variant}: deadline={result.DeadlineSatisfaction:F6}, interventions={interventions}");

                /// <summary>Replaces only legal candidates during the registered prefix and records actual changes.</summary>
                int? Intervene(EconomyDecisionContext context, IReadOnlyList<EconomyActionCandidate> candidates, EconomyDecision decision)
                {
                    if (variant == "identity") return null;
                    int tick = context.Observation.Tick;
                    int end = variant == "first" ? 15000 : int.Parse(variant[7..], System.Globalization.CultureInfo.InvariantCulture);
                    if (tick >= end || variant == "first" && interventions > 0) return null;
                    var action = decision.Actions.FirstOrDefault()?.Action;
                    var preferred = teacher.Decide(context).Actions.FirstOrDefault()?.Action;
                    if (action == preferred) return null;
                    for (int index = 0; index < candidates.Count; index++)
                    {
                        if (candidates[index].Action != preferred) continue;
                        changes.Add(new { Tick = tick, Original = action, Replacement = preferred });
                        interventions++;
                        return index;
                    }
                    throw new InvalidOperationException("Teacher alternative is absent from the legal shortlist.");
                }
            }
        }
    }
}
