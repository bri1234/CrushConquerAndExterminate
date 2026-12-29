namespace GameAi.EconomyModel;

/// <summary>Small dense tanh network with one hidden layer and a scalar action score.</summary>
internal static class EconomyNetwork
{
    /// <summary>Includes hidden biases; an output bias is unnecessary for ranking candidates.</summary>
    public static int WeightCount(int hidden, int features = EconomyFeatureEncoder.Count) => DenseRankingNetwork.WeightCount(hidden, features);

    /// <summary>Evaluates one candidate and optionally exposes hidden activations for backpropagation.</summary>
    public static double Score(ReadOnlySpan<double> weights, int hidden, ReadOnlySpan<double> features, Span<double> activations)
        => DenseRankingNetwork.Score(weights, hidden, features, activations);
}
