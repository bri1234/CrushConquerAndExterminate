namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>A positive return favors the first alternative. The baseline adjusts the second pass only.</summary>
internal sealed record Preference(double[] First, double[] Second, double Return, double Baseline = 0);

/// <summary>Fits only the output layer, reusing hidden activations for every epoch.</summary>
internal static class PreferenceFit
{
    /// <summary>Continues a frozen encoder with logistic ranking followed by bounded return-weighted updates.</summary>
    internal static double[] Train(double[] checkpoint, int hidden, Preference[] pairs, int seed, CancellationToken token,
        Action<double[]>? afterEpoch = null)
    {
        if (pairs.Length == 0) throw new InvalidDataException("No measured preferences.");
        var weights = checkpoint.ToArray();
        var random = new Random(seed);
        var rows = pairs.Select(pair =>
        {
            var first = new double[hidden];
            var second = new double[hidden];
            DenseRankingNetwork.Score(checkpoint, hidden, pair.First, first);
            DenseRankingNetwork.Score(checkpoint, hidden, pair.Second, second);
            for (int i = 0; i < hidden; i++) first[i] -= second[i];
            return (pair, delta: first);
        }).ToArray();

        int offset = weights.Length - hidden;
        for (int epoch = 0; epoch < 32; epoch++)
        {
            token.ThrowIfCancellationRequested();
            random.Shuffle(rows);
            foreach (var (pair, delta) in rows)
            {
                double margin = 0;
                for (int i = 0; i < hidden; i++) margin += weights[offset + i] * delta[i];
                double sign = Math.Sign(pair.Return);
                double strength = epoch < 8 ? .25 : Math.Clamp((pair.Return - pair.Baseline) * sign, 0, 1);
                double step = .08 * strength * sign / (1 + Math.Exp(Math.Clamp(sign * margin, -40, 40)));
                for (int i = 0; i < hidden; i++) weights[offset + i] += step * delta[i];
            }
            afterEpoch?.Invoke(weights);
        }
        return weights;
    }
}
