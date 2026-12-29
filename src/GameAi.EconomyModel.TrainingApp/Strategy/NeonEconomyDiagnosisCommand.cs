using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Records economic ranking and commitments on development cases without fitting or playing final tests.</summary>
internal static class NeonEconomyDiagnosisCommand
{
    private static readonly JsonSerializerOptions Json = TrainingJson.CompactReportsWithEnums;

    /// <summary>Compares urgent and scarce-development trajectories against the reference in a new evidence directory.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--experiment", "--model", "--output");
        string modelPath = Path.GetFullPath(options["--model"]);
        string output = Path.GetFullPath(options["--output"]);
        ExperimentDirectory.EnsureAvailable(output);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(options["--experiment"], "episodes.json")));
        var episodes = manifest.RootElement.EnumerateArray()
            .Where(row => row.GetProperty("Split").GetString() is "training" or "validation")
            .Select(row => row.GetProperty("Episode").Deserialize<EconomyHeadlessEpisode>(Json)
                ?? throw new InvalidDataException("Missing development episode."))
            .Where(episode => episode.Category is "saving-urgent" or "expansion-scarcity").ToArray();
        if (episodes.Length == 0)
        {
            throw new InvalidDataException("No urgent or scarce development cases found.");
        }
        var model = NeuralEconomyModel.Load(modelPath);
        var definitions = episodes.Select(episode => episode.Faction).Distinct()
            .ToDictionary(faction => faction, faction => GameEconomyDefinitions.Capture(faction));
        ExperimentDirectory.Create(output);
        TrainingJson.Write(output, "provenance.json", new
        {
            Model = modelPath, ModelSha256 = Hash(modelPath),
            ManifestSha256 = Hash(Path.Combine(options["--experiment"], "episodes.json")),
            Encoder = model.EncoderSchema, FinalCasesPlayed = 0,
            Runtime = Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
                .ToDictionary(path => Path.GetFileName(path)!, Hash),
        }, Json);
        var factory = new EconomyHeadlessPlayerAiFactory();
        PlayerAiCatalog.Register(factory);
        var evaluator = new EconomyHeadlessEvaluator(factory);
        var reports = new List<object>();
        foreach (var episode in episodes)
        {
            var definition = definitions[episode.Faction];
            foreach (bool neural in new[] { false, true })
            {
                token.ThrowIfCancellationRequested();
                using var trace = File.CreateText(Path.Combine(output, $"{episode.Name}-{(neural ? "neural" : "reference")}.jsonl"));
                var reference = new ReferenceEconomyPolicy();
                var report = evaluator.Evaluate(episode, definition, neural ? model : null,
                    cancellationToken: token, captureTimeline: true,
                    playerFactory: setup => new EconomyHeadlessPlayerAi(setup, definition, episode, neural ? model : null,
                        controller: new NeonEconomyTrainingController(setup.RandomSeed), decisionObserver: Observe));
                reports.Add(new { episode.Name, Neural = neural, Report = report });
                TrainingJson.Write(output, "report.json", reports, Json);
                Console.WriteLine($"{episode.Name} {(neural ? "neural" : "reference")}: {report.Evaluation.Fitness:F6}, deadline={report.DeadlineSatisfaction:F6}");

                /// <summary>Writes detached permitted inputs and all scores without influencing the selected action.</summary>
                void Observe(EconomyDecisionContext context, IReadOnlyList<EconomyActionCandidate> candidates, EconomyDecision decision)
                {
                    var preferred = reference.Decide(context).Actions.FirstOrDefault()?.Action;
                    trace.WriteLine(JsonSerializer.Serialize(new
                    {
                        context.Observation.Tick, PhaseTick = episode.PhaseAt(context.Observation.Tick).Tick,
                        context.Observation.Resources, context.SpendableResources, context.CommittedResources,
                        context.Constraints.ResourceReserve, context.Observation.Metrics,
                        context.Observation.Orders, context.Observation.Buildings, context.Observation.Sources,
                        Pending = context.PendingActions.Select(pending => new { pending.Intent.Action, pending.ReservedResources }),
                        Goals = context.Demand.Goals.Select(goal => new { goal.Id, goal.Priority, goal.DeadlineTick, Progress = context.GetProgress(goal.Id) }),
                        Selected = decision.Actions.FirstOrDefault()?.Action, Preferred = preferred,
                        Candidates = candidates.Select(candidate => new
                        {
                            candidate.Action, candidate.GoalId,
                            Product = candidate.Action is { ProductId: > 0 } action ? definition.Products[action.ProductId].Name : null,
                            Features = EconomyFeatureEncoder.Encode(context, candidate, model.FeatureCount, model.MaskUpgradeContext),
                            Score = model.Score(EconomyFeatureEncoder.Encode(context, candidate, model.FeatureCount, model.MaskUpgradeContext)),
                        }),
                    }, Json));
                }
            }
        }
    }

    /// <summary>Hashes input evidence and executed assemblies without changing their metadata.</summary>
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
