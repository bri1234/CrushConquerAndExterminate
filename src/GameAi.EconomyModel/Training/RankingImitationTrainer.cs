namespace GameAi.EconomyModel;

/// <summary>Shared seeded CPU softmax imitation for dense candidate-ranking networks.</summary>
public static class RankingImitationTrainer
{
    /// <summary>Fits only supplied examples and returns detached weights and measured cross-entropy.</summary>
    public static (double[] Weights, double InitialLoss, double FinalLoss) Train(
        IReadOnlyList<RankingImitationSample> samples, int features, EconomyNetworkTrainingSettings settings,
        Action<EconomyTrainingProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ValidateSamples(samples, features, settings);
        var random = new Random(settings.Seed);
        int hidden = settings.HiddenUnits;
        var weights = new double[DenseRankingNetwork.WeightCount(hidden, features)];
        for (int i = 0; i < weights.Length; i++)
        {
            weights[i] = (random.NextDouble() * 2 - 1) / Math.Sqrt(features);
        }
        return Fit(samples, weights, settings, random, progress, cancellationToken);
    }

    /// <summary>Fits detached existing weights without random reinitialization or mutation of the caller's checkpoint.</summary>
    public static (double[] Weights, double InitialLoss, double FinalLoss) Continue(
        IReadOnlyList<RankingImitationSample> samples, int features, IReadOnlyList<double> initialWeights,
        EconomyNetworkTrainingSettings settings, Action<EconomyTrainingProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateSamples(samples, features, settings);
        ArgumentNullException.ThrowIfNull(initialWeights);
        if (initialWeights.Count != DenseRankingNetwork.WeightCount(settings.HiddenUnits, features) ||
            initialWeights.Any(weight => !double.IsFinite(weight) || Math.Abs(weight) > 100))
        {
            throw new ArgumentException("Invalid initial weights.", nameof(initialWeights));
        }
        return Fit(samples, initialWeights.ToArray(), settings, new Random(settings.Seed), progress, cancellationToken);
    }

    /// <summary>Rejects inconsistent examples and settings before allocating or updating parameters.</summary>
    private static void ValidateSamples(IReadOnlyList<RankingImitationSample> samples, int features, EconomyNetworkTrainingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        if (samples.Count == 0 || features < 1 || samples.Any(sample => sample is null || sample.FeatureCount != features))
        {
            throw new ArgumentException("Training requires consistent nontrivial demonstrations.", nameof(samples));
        }
    }

    /// <summary>Applies the common seeded epoch loop to caller-detached initialized or continued weights.</summary>
    private static (double[] Weights, double InitialLoss, double FinalLoss) Fit(
        IReadOnlyList<RankingImitationSample> samples, double[] weights, EconomyNetworkTrainingSettings settings,
        Random random, Action<EconomyTrainingProgress>? progress, CancellationToken cancellationToken)
    {
        int hidden = settings.HiddenUnits;
        double initial = Loss(samples, weights, hidden);
        int[] order = Enumerable.Range(0, samples.Count).ToArray();
        var gradient = new double[weights.Length];
        for (int epoch = 0; epoch < settings.Epochs; epoch++)
        {
            random.Shuffle(order);
            foreach (int index in order)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Update(samples[index], weights, hidden, settings.LearningRate / (1 + epoch * 0.05), gradient);
            }
            progress?.Invoke(new("imitation-loss", epoch + 1, Loss(samples, weights, hidden)));
        }
        return (weights, initial, Loss(samples, weights, hidden));
    }

    /// <summary>Computes stable mean cross-entropy.</summary>
    private static double Loss(IReadOnlyList<RankingImitationSample> samples, double[] weights, int hidden)
    {
        double loss = 0;
        foreach (var sample in samples)
        {
            var scores = sample.Features.Select(vector => DenseRankingNetwork.Score(weights, hidden, vector, [])).ToArray();
            double maximum = scores.Max();
            loss += maximum + Math.Log(scores.Sum(score => Math.Exp(score - maximum))) - scores[sample.Target];
        }
        return loss / samples.Count;
    }

    /// <summary>Backpropagates all alternatives before one clipped gradient update.</summary>
    private static void Update(RankingImitationSample sample, double[] weights, int hidden, double rate, double[] gradient)
    {
        Array.Clear(gradient);
        var activations = new double[sample.CandidateCount * hidden];
        var scores = new double[sample.CandidateCount];
        for (int c = 0; c < scores.Length; c++)
        {
            scores[c] = DenseRankingNetwork.Score(weights, hidden, sample.Features[c], activations.AsSpan(c * hidden, hidden));
        }
        double maximum = scores.Max();
        double total = scores.Sum(score => Math.Exp(score - maximum));
        int features = sample.FeatureCount;
        int stride = features + 1;
        int output = hidden * stride;
        for (int c = 0; c < scores.Length; c++)
        {
            double error = Math.Exp(scores[c] - maximum) / total - (c == sample.Target ? 1 : 0);
            for (int h = 0; h < hidden; h++)
            {
                double activation = activations[c * hidden + h];
                gradient[output + h] += error * activation;
                double delta = error * weights[output + h] * (1 - activation * activation);
                int offset = h * stride;
                for (int i = 0; i < features; i++)
                {
                    gradient[offset + i] += delta * sample.Features[c][i];
                }
                gradient[offset + features] += delta;
            }
        }
        double norm = Math.Sqrt(gradient.Sum(value => value * value));
        double scale = rate / Math.Max(1, norm / 5);
        for (int i = 0; i < weights.Length; i++)
        {
            weights[i] = Math.Clamp(weights[i] - scale * gradient[i], -100, 100);
        }
    }
}
