namespace GameAi.EconomyModel;

/// <summary>Shared dense tanh scorer for economic actions and strategic target packages.</summary>
public static class DenseRankingNetwork
{
    /// <summary>Counts hidden input weights, hidden biases and scalar output weights.</summary>
    public static int WeightCount(int hidden, int features) => checked(hidden * (features + 2));

    /// <summary>Evaluates validated parameters, optionally exposing hidden activations for backpropagation.</summary>
    public static double Score(ReadOnlySpan<double> weights, int hidden, ReadOnlySpan<double> features, Span<double> activations)
    {
        if (hidden < 1 || weights.Length != WeightCount(hidden, features.Length) || !activations.IsEmpty && activations.Length != hidden)
        {
            throw new ArgumentException("Invalid ranking network dimensions.");
        }
        int stride = features.Length + 1;
        int output = hidden * stride;
        double score = 0;
        for (int h = 0; h < hidden; h++)
        {
            int offset = h * stride;
            double sum = weights[offset + features.Length];
            for (int i = 0; i < features.Length; i++)
            {
                sum += features[i] * weights[offset + i];
            }
            double value = Math.Tanh(sum);
            if (!activations.IsEmpty)
            {
                activations[h] = value;
            }
            score += value * weights[output + h];
        }
        return score;
    }
}
