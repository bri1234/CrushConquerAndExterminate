using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Placement;
using GameAi.AiBotNeon.Strategy;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Creates independent training checkpoints from the six deployed policies.</summary>
internal static class NeonWideModels
{
    /// <summary>Writes a complete evaluation bundle and a separate, untrained state value model.</summary>
    internal static void Create(string directory)
    {
        var source = NeonModelBundle.LoadEmbedded();
        source.ValidateComplete();
        ExperimentDirectory.Create(directory);

        var economy = source.EconomyModel;
        var strategy = source.StrategyModel;
        var combat = source.CombatModel!;
        var composition = source.CompositionModel!;
        var exploration = source.ExplorationModel!;
        var placement = source.PlacementModel!;

        new NeuralEconomyModel(128, Widen(economy.CopyWeights(), economy.HiddenUnits, 128, economy.Seed),
            economy.Seed, economy.FeatureCount, economy.MaskUpgradeContext).Save(Path.Combine(directory, "economy.json"));
        new NeuralStrategyModel(128, Widen(strategy.CopyWeights(), strategy.HiddenUnits, 128, strategy.Seed),
            strategy.Seed).Save(Path.Combine(directory, "strategy.json"));
        new NeuralCombatModel(96, Widen(combat.CopyWeights(), combat.HiddenUnits, 96, combat.Seed),
            combat.Seed).Save(Path.Combine(directory, "combat.json"));
        new NeuralCompositionModel(128, Widen(composition.CopyWeights(), composition.HiddenUnits, 128, composition.Seed),
            composition.Seed, composition.Motorized).Save(Path.Combine(directory, "composition.json"));
        new NeuralExplorationModel(64, Widen(exploration.CopyWeights(), exploration.HiddenUnits, 64, exploration.Seed),
            exploration.Seed).Save(Path.Combine(directory, "exploration.json"));
        new NeuralPlacementModel(64, Widen(placement.CopyWeights(), placement.HiddenUnits, 64, placement.Seed),
            placement.Seed).Save(Path.Combine(directory, "placement.json"));

        Manifest(directory);
        new NeonValueNetwork(seed: 241225).Save(Path.Combine(directory, "value-initial.json"));
    }

    /// <summary>Rehashes all six frozen files and verifies the resulting evaluation bundle.</summary>
    internal static void Manifest(string directory)
    {
        var manifest = new Dictionary<string, string> { ["Format"] = NeonModelBundle.Schema };
        foreach (string role in new[] { "Economy", "Strategy", "Combat", "Composition", "Exploration", "Placement" })
        {
            string file = role.ToLowerInvariant() + ".json";
            manifest[role + "Model"] = file;
            manifest[role + "Sha256"] = NeonModelBundle.ComputeHash(File.ReadAllBytes(Path.Combine(directory, file)));
        }
        TrainingJson.Write(directory, "bundle.json", manifest, TrainingJson.Strict);
        NeonModelBundle.Load(Path.Combine(directory, "bundle.json")).ValidateComplete();
    }

    /// <summary>Preserves neuron order and scores. New tanh units have distinct inputs and zero output weights.</summary>
    internal static double[] Widen(double[] weights, int oldWidth, int width, int seed)
    {
        if (width <= oldWidth) throw new ArgumentOutOfRangeException(nameof(width));
        int features = weights.Length / oldWidth - 2;
        int stride = features + 1;
        var widened = new double[DenseRankingNetwork.WeightCount(width, features)];
        Array.Copy(weights, widened, oldWidth * stride);
        Array.Copy(weights, oldWidth * stride, widened, width * stride, oldWidth);

        var random = new Random(seed);
        double scale = Math.Sqrt(6.0 / (features + width));
        for (int unit = oldWidth; unit < width; unit++)
        {
            for (int input = 0; input < features; input++)
                widened[unit * stride + input] = (2 * random.NextDouble() - 1) * scale;
        }
        return widened;
    }
}
