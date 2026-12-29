using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameCoreLib.Ai;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Optimizes small changes in the neural scores using paired outcomes against frozen opponents.</summary>
internal static class OutcomeStudy
{
    /// <summary>Continuous output contributions from additional hidden units. Zero retains the original policy.</summary>
    internal sealed record Adjustment(double Approach, double Focus, double Raid, double Cohesion, double Finish);

    /// <summary>Expands a frozen checkpoint with smooth features for movement, local advantage and target selection.</summary>
    internal static NeuralCombatModel Adapt(NeuralCombatModel model, Adjustment change)
    {
        const int width = 96;
        int stride = model.InputCount + 1;
        var weights = NeonWideModels.Widen(model.CopyWeights(), model.HiddenUnits, width, 18001);
        int neuron = model.HiddenUnits;
        Add(change.Approach, 3.8, (CombatFeatures.GroupSize, -32), (CombatFeatures.ThreatensHome, -9),
            (CombatFeatures.TargetRange, 2), ((int)CombatAction.Move, 14));
        Add(change.Focus, 3.5, (CombatFeatures.GroupSize, -32), (CombatFeatures.ThreatensHome, -9),
            ((int)CombatAction.AttackUnit, 14));
        Add(change.Raid, -3, (CombatFeatures.EconomicTarget, 5), (CombatFeatures.ThreatensHome, -6),
            (CombatFeatures.LocalPowerShare, 1), ((int)CombatAction.AttackStructure, 14));
        Add(change.Raid, -3, (CombatFeatures.EconomicTarget, 5), (CombatFeatures.ThreatensHome, -6),
            ((int)CombatAction.AttackUnit, 14));
        Add(change.Cohesion, 3, (CombatFeatures.EnemyVisible, -8), (CombatFeatures.GroupSize, -12),
            ((int)CombatAction.Gather, 14));
        Add(change.Finish, 1.5, (CombatFeatures.TargetHealth, -3), (CombatFeatures.TravelDistance, -6),
            ((int)CombatAction.AttackUnit, 14));
        return new NeuralCombatModel(width, weights, 18001);

        /// <summary>The last input is the action indicator. Saturation suppresses the signal on unrelated options.</summary>
        void Add(double gain, double bias, params (int Index, double Value)[] terms)
        {
            int offset = neuron * stride;
            Array.Clear(weights, offset, stride);
            foreach (var term in terms) weights[offset + term.Index] = term.Value;
            weights[offset + stride - 1] = bias - terms[^1].Value;
            weights[width * stride + neuron++] = gain / 2;
        }
    }

    /// <summary>Independent train and validation rounds with two sides and all nine matchups against each opponent.</summary>
    internal static LeagueCase[] Round(int round) => SequenceStudy.NewCases().Select((c, i) => c with
    {
        Seed = 8200000 + round * 100 + i, Fog = (i + round) % 2 == 0,
        Tech = 3 + (i + i / 3 + i / 9 + round) % 3, Ticks = 800
    }).ToArray();

    /// <summary>Ranks only on training games. Validation and tactical checks run once for the winning weights.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--seconds"], "--output");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(Seconds(options)));
        token = limit.Token;
        string path = options["--output"];
        ExperimentDirectory.Create(path);
        var source = NeonModelBundle.LoadEmbedded();
        var builds = NeonLeague.Register(source, source, source);
        Adjustment[] population = [new(0, 0, 0, 0, 0), new(17, 0, 0, 0, 0), new(30, 0, 0, 0, 0),
            new(0, 14, 0, 0, 0), new(17, 8, 0, 0, 8), new(24, 0, 0, 0, 10),
            new(0, 0, 0, 0, 14), new(14, -5, 0, 0, 0), new(23, 8, 0, 0, 0)];
        Write(path, "inputs.json", new { builds, source.Id, population });
        var rows = new List<(int Index, double Fitness)>();
        for (int i = 0; i < population.Length; i++)
        {
            string id = $"actor-{i}";
            var sub = Path.Combine(path, id);
            Directory.CreateDirectory(sub);
            var model = Adapt(source.CombatModel!, population[i]);
            CombatContinuation.Save(sub, source, model);
            PlayerAiCatalog.Register(new LeagueBot(id, NeonModelBundle.Load(Path.Combine(sub, "bundle.json"))));
            var games = (from c in Round(0) from side in new[] { false, true } select (c, side))
                .AsParallel().AsOrdered().WithDegreeOfParallelism(8).WithCancellation(token).Select(j =>
                {
                    var game = NeonLeague.Play(j.c, j.side, i != 0, "screen", token, id, 8 + j.c.Seed % 6, 2);
                    if (game.Illegal > 0 || game.Failures > 0 || game.Conflict) throw new InvalidDataException("Unsafe training game.");
                    return new { j.c, Game = game with { Times = [] } };
                }).ToArray();
            double fitness = games.Average(r => r.Game.Result ?? .5);
            rows.Add((i, fitness));
            Write(sub, "train.json", new { fitness, games });
            Console.WriteLine($"{id}: {fitness:F4}");
        }
        var best = rows.MaxBy(r => r.Fitness);
        CombatContinuation.Save(path, source, Adapt(source.CombatModel!, population[best.Index]));
        var candidate = NeonModelBundle.Load(Path.Combine(path, "bundle.json"));
        PlayerAiCatalog.Register(new LeagueBot("trained", candidate));
        Write(path, "selection.json", new { best.Index, best.Fitness, candidate.Id });
        EncounterStudy.Evaluate(path, "holdout", Round(1), token, (11, -2));
        EncounterStudy.Evaluate(path, "screen", NeonLeague.Schedule("screen"), token);
        CombatContinuation.Replay(path, source, candidate.CombatModel!, token);
    }
}
