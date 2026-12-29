namespace GameAi.EconomyModel;

/// <summary>Fits economic action scores using the shared CPU ranking trainer.</summary>
public static class EconomyImitationTrainer
{
    /// <summary>Trains detached weights and reports measured imitation loss.</summary>
    public static (NeuralEconomyModel Model, double InitialLoss, double FinalLoss) Train(
        IReadOnlyList<EconomyImitationSample> samples, EconomyNetworkTrainingSettings settings,
        Action<EconomyTrainingProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var result = RankingImitationTrainer.Train(Examples(samples, settings.MaskUpgradeContext), EconomyFeatureEncoder.Count,
            settings, progress, cancellationToken);
        return (new(settings.HiddenUnits, result.Weights, settings.Seed, maskUpgradeContext: settings.MaskUpgradeContext), result.InitialLoss, result.FinalLoss);
    }

    /// <summary>Continues a current-schema checkpoint while preserving its architecture, seed and mask.</summary>
    public static (NeuralEconomyModel Model, double InitialLoss, double FinalLoss) Continue(
        NeuralEconomyModel initial, IReadOnlyList<EconomyImitationSample> samples, EconomyNetworkTrainingSettings settings,
        Action<EconomyTrainingProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(settings);
        if (initial.FeatureCount != EconomyFeatureEncoder.Count || initial.HiddenUnits != settings.HiddenUnits ||
            initial.Seed != settings.Seed || initial.MaskUpgradeContext != settings.MaskUpgradeContext)
        {
            throw new ArgumentException("Continuation requires matching current-schema architecture, seed and mask.");
        }
        var result = RankingImitationTrainer.Continue(Examples(samples, initial.MaskUpgradeContext), initial.FeatureCount,
            initial.CopyWeights(), settings, progress, cancellationToken);
        return (new(initial.HiddenUnits, result.Weights, initial.Seed,
            initial.FeatureCount, initial.MaskUpgradeContext), result.InitialLoss, result.FinalLoss);
    }

    /// <summary>Detaches reusable examples and applies the model's effective ablation mask.</summary>
    private static RankingImitationSample[] Examples(IReadOnlyList<EconomyImitationSample> samples, bool mask)
    {
        ArgumentNullException.ThrowIfNull(samples);
        return samples.Select(sample => new RankingImitationSample(Features(sample), sample.Target)).ToArray();

        /// <summary>Masks fresh vectors without changing recorded demonstrations.</summary>
        IEnumerable<double[]> Features(EconomyImitationSample sample)
        {
            foreach (var original in sample.Features)
            {
                var vector = (double[])original.Clone();
                if (mask) Array.Clear(vector, EconomyFeatureEncoder.SchedulingCount, EconomyFeatureEncoder.Count - EconomyFeatureEncoder.SchedulingCount);
                yield return vector;
            }
        }
    }
}
