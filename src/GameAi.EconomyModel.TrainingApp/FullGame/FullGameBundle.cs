using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Strategy;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Placement;

namespace GameAi.EconomyModel.TrainingApp.FullGame;

/// <summary>Writes complete immutable checkpoints, changing only one explicitly selected policy.</summary>
internal static class FullGameBundle
{
    internal static readonly string[] Policies = ["strategy", "economy", "combat", "composition", "exploration", "placement"];

    /// <summary>Detaches the selected policy for the existing bounded mutation optimizer.</summary>
    internal static double[] Weights(NeonModelBundle bundle, string policy) => policy switch
    {
        "strategy" => bundle.StrategyModel.CopyWeights(), "economy" => bundle.EconomyModel.CopyWeights(),
        "combat" => bundle.CombatModel!.CopyWeights(), "composition" => bundle.CompositionModel!.CopyWeights(),
        "exploration" => bundle.ExplorationModel!.CopyWeights(), "placement" => bundle.PlacementModel!.CopyWeights(),
        _ => throw new ArgumentException("Unknown policy."),
    };

    /// <summary>Saves all six exact models with normalized hashes; each match references this retained directory.</summary>
    internal static NeonModelBundle Save(NeonModelBundle source, string directory, string? policy = null, double[]? weights = null, int seed = 7272)
    {
        if (source.PlacementModel is null) throw new ArgumentException("NN7 requires all six NN6 policies.");
        if (policy is not null && (!Policies.Contains(policy) || weights is null)) throw new ArgumentException("Invalid mutation.");
        ExperimentDirectory.Create(directory);
        var economy = source.EconomyModel;
        var strategy = source.StrategyModel;
        var combat = source.CombatModel!;
        var composition = source.CompositionModel!;
        var exploration = source.ExplorationModel!;
        var placement = source.PlacementModel;
        (policy == "economy" ? new NeuralEconomyModel(economy.HiddenUnits, weights!, seed, economy.FeatureCount, economy.MaskUpgradeContext) : economy).Save(Path.Combine(directory, "economy.json"));
        (policy == "strategy" ? new NeuralStrategyModel(strategy.HiddenUnits, weights!, seed) : strategy).Save(Path.Combine(directory, "strategy.json"));
        (policy == "combat" ? new NeuralCombatModel(combat.HiddenUnits, weights!, seed) : combat).Save(Path.Combine(directory, "combat.json"));
        (policy == "composition" ? new NeuralCompositionModel(composition.HiddenUnits, weights!, seed, composition.Motorized) : composition).Save(Path.Combine(directory, "composition.json"));
        (policy == "exploration" ? new NeuralExplorationModel(exploration.HiddenUnits, weights!, seed) : exploration).Save(Path.Combine(directory, "exploration.json"));
        (policy == "placement" ? new NeuralPlacementModel(placement.HiddenUnits, weights!, seed) : placement).Save(Path.Combine(directory, "placement.json"));
        var manifest = new Dictionary<string, string> { ["Format"] = NeonModelBundle.Schema };
        foreach (string name in Policies)
        {
            string prefix = char.ToUpperInvariant(name[0]) + name[1..];
            manifest[prefix + "Model"] = name + ".json";
            manifest[prefix + "Sha256"] = NeonModelBundle.ComputeHash(File.ReadAllBytes(Path.Combine(directory, name + ".json")));
        }
        string path = Path.Combine(directory, "bundle.json");
        TrainingJson.Write(directory, "bundle.json", manifest, TrainingJson.Reports);
        return NeonModelBundle.Load(path);
    }
}
