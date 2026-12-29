namespace GameAi.EconomyModel;

/// <summary>Improves economic weights using the shared optimizer and an external episode evaluator.</summary>
public static class EconomyNetworkOptimizer
{
    /// <summary>Generates mutations serially and evaluates isolated candidates in parallel.</summary>
    public static (NeuralEconomyModel Model, double Fitness) Optimize(NeuralEconomyModel initial,
        EconomyNetworkTrainingSettings settings, Func<NeuralEconomyModel, CancellationToken, double> evaluate,
        Action<EconomyTrainingProgress>? progress = null, Action<NeuralEconomyModel>? checkpoint = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(evaluate);
        settings.Validate();
        if (initial.HiddenUnits != settings.HiddenUnits)
        {
            throw new ArgumentException("Model width differs from training settings.", nameof(initial));
        }
        return RankingNetworkOptimizer.Optimize(initial, settings, model => model.CopyWeights(),
            weights => new NeuralEconomyModel(initial.HiddenUnits, weights, settings.Seed, initial.FeatureCount, initial.MaskUpgradeContext),
            evaluate, progress, checkpoint, cancellationToken);
    }
}
