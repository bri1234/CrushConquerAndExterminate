namespace GameAi.EconomyModel;

/// <summary>Detached normalized candidate vectors and one teacher-selected ranking target.</summary>
public sealed class RankingImitationSample
{
    internal double[][] Features { get; }
    /// <summary>Gets the teacher's chosen candidate index.</summary>
    public int Target { get; }
    /// <summary>Gets the number of competing alternatives.</summary>
    public int CandidateCount => Features.Length;
    /// <summary>Gets the common input width.</summary>
    public int FeatureCount => Features[0].Length;

    /// <summary>Copies and validates a nontrivial ranking example.</summary>
    public RankingImitationSample(IEnumerable<double[]> features, int target)
    {
        ArgumentNullException.ThrowIfNull(features);
        Features = features.Select(vector => vector is null ? throw new ArgumentException("Null feature vector.") : (double[])vector.Clone()).ToArray();
        if (Features.Length < 2 || target < 0 || target >= Features.Length || Features[0].Length == 0 ||
            Features.Any(vector => vector.Length != Features[0].Length || vector.Any(value => !double.IsFinite(value) || value is < -1 or > 1)))
        {
            throw new ArgumentException("Invalid candidate features or target.");
        }
        Target = target;
    }

    /// <summary>Copies demonstration features for independent serialization and replay.</summary>
    public double[][] CopyFeatures() => Features.Select(vector => (double[])vector.Clone()).ToArray();
}
