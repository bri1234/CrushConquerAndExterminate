using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Placement;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.Combat;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Headless;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Tests a bounded two-way strategic shortlist against passive and reinforced resistance.</summary>
internal static class ObjectiveTrials
{
    /// <summary>Shares a single opening across policy trials, keeping fitted policies isolated.</summary>
    internal static void Run(string output, string valueFile, CancellationToken token)
    {
        var value = NeonValueNetwork.Load(valueFile);
        var roles = new[] { "strategy", "combat", "exploration", "composition", "economy", "placement" };
        var starts = Factions.Select((faction, i) =>
        {
            var episode = new CombatEpisode("camp", faction, 7301 + i, 2400, 0);
            var match = Start(episode);
            int extractor = GameEconomyDefinitions.Capture(faction).Roles[BuildOrderRoles.OilExtractor];
            for (int n = 0; n < 2; n++)
                match.State.Map.AddEntity(CompositionScenarioSetup.Building(extractor, 65, 38 + 12 * n, 8700 + n, 2));
            var opening = match.CaptureFork();
            Advance(match, 1200, token);
            var early = match.CaptureFork();
            Advance(match, 3200, token);
            return (episode, opening, early, developed: match.CaptureFork());
        }).ToArray();
        foreach (string role in roles)
        {
            var trials = starts.AsParallel().AsOrdered().WithDegreeOfParallelism(3).WithCancellation(token)
                .Select(s => Probe(role, s.episode, role switch
                {
                    "placement" or "economy" => s.opening,
                    "composition" or "strategy" => s.developed,
                    _ => s.early
                }, value, token)).ToArray();
            Write(output, role + "-trials.json", trials);
            var pairs = trials.Select(trial => trial.Pair).OfType<Preference>().ToArray();
            Console.WriteLine($"{role} usable={pairs.Length}");
            if (pairs.Length > 0) Fit(role, output, pairs, token);
        }
    }

    /// <summary>Records the branch effects and the critic's shadow prediction for audit.</summary>
    private sealed record Comparison(string Faction, string? Objective, int Tick, Position[] Outcomes, Preference? Pair);

    /// <summary>Requires consistent effects under both responses. Production and boarding alone receive no credit.</summary>
    private static Comparison Probe(string role, CombatEpisode episode, Func<IMatchObserver?, HeadlessMatch> fork,
        NeonValueNetwork value, CancellationToken token)
    {
        ObjectiveProbe? first = null;
        var outcomes = new List<Position>();
        foreach (var (adverse, intervene) in new[] { (false, false), (false, true), (true, false), (true, true) })
        {
            var match = fork(null);
            var probe = new ObjectiveProbe(intervene);
            probe.Attach(match, role);
            int end = match.CurrentTick + 800;
            while (probe.Tick < 0 && !match.IsComplete && match.CurrentTick < end)
                Advance(match, match.CurrentTick + 1, token);
            first ??= probe;
            if (first.Tick != probe.Tick || !first.First.SequenceEqual(probe.First) || !first.Second.SequenceEqual(probe.Second))
                throw new InvalidDataException("Strategic fork did not reproduce the decision.");
            if (probe.Tick < 0) return new(episode.Faction.ToString(), null, -1, [], null);
            if (adverse && !match.IsComplete) CombatScenario.Reinforce(match, episode, 12);
            Advance(match, probe.Tick + 1200, token);
            outcomes.Add(DecisionTrials.Read(match));
        }
        double normal = Effect(outcomes[0]) - Effect(outcomes[1]);
        double adverseEffect = Effect(outcomes[2]) - Effect(outcomes[3]);
        double baseline = .05 * (value.Predict(outcomes[0].State) - value.Predict(outcomes[1].State)
            + value.Predict(outcomes[2].State) - value.Predict(outcomes[3].State));
        Preference? pair = normal * adverseEffect <= 0 || Math.Min(Math.Abs(normal), Math.Abs(adverseEffect)) < .1
            ? null : new(first!.First, first.Second, Math.Tanh((normal + adverseEffect) / 8), baseline);
        return new(episode.Faction.ToString(), first!.Objective, first.Tick, outcomes.ToArray(), pair);
    }

    /// <summary>Rewards delayed enemy damage, survival, protected buildings and actual income.</summary>
    private static double Effect(Position p) => p.Outcome is double score ? (score - .5) * 1000 :
        p.Kills - p.Losses - p.EnemyHealth / 1000.0 + 4 * (p.Buildings - p.EnemyBuildings) + p.State[1];

    /// <summary>Fits only the policy that generated the changed decision, never stacking untested candidates.</summary>
    internal static void Fit(string role, string output, Preference[] pairs, CancellationToken token)
    {
        var source = NeonModelBundle.LoadEmbedded();
        string file = Path.Combine(output, role + ".json");
        const int seed = 7521;
        switch (role)
        {
            case "strategy": new NeuralStrategyModel(128, FitHead(source.StrategyModel.CopyWeights(), 128), seed).Save(file); break;
            case "combat": new NeuralCombatModel(96, FitHead(source.CombatModel!.CopyWeights(), 96), seed).Save(file); break;
            case "composition": new NeuralCompositionModel(128, FitHead(source.CompositionModel!.CopyWeights(), 128), seed, source.CompositionModel.Motorized).Save(file); break;
            case "exploration": new NeuralExplorationModel(64, FitHead(source.ExplorationModel!.CopyWeights(), 64), seed).Save(file); break;
            case "placement": new NeuralPlacementModel(64, FitHead(source.PlacementModel!.CopyWeights(), 64), seed).Save(file); break;
            case "economy":
                var economy = source.EconomyModel;
                new NeuralEconomyModel(128, FitHead(economy.CopyWeights(), 128), seed, economy.FeatureCount, economy.MaskUpgradeContext).Save(file);
                break;
        }

        /// <summary>Starts each experiment with the deployed scores.</summary>
        double[] FitHead(double[] weights, int width)
        {
            int old = weights.Length / (pairs[0].First.Length + 2);
            return PreferenceFit.Train(NeonWideModels.Widen(weights, old, width, seed), width, pairs, seed, token);
        }
    }
}
