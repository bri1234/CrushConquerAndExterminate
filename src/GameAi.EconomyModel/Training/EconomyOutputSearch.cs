namespace GameAi.EconomyModel;

/// <summary>Searches only the learned output weights while preserving recorded training decisions and half their margins.</summary>
public sealed class EconomyOutputSearch
{
    private readonly NeuralEconomyModel _initial;
    private readonly double[] _weights;
    private readonly int _offset;
    private readonly IReadOnlyList<RankingImitationSample> _anchors;
    private readonly List<Constraint> _constraints = [];

    /// <summary>Counts proposals that could not satisfy all recorded decisions and reverted to the initial checkpoint.</summary>
    public int ProjectionFallbacks { get; private set; }

    /// <summary>Builds linear output constraints from frozen hidden activations, without teacher labels or inference rules.</summary>
    public EconomyOutputSearch(NeuralEconomyModel initial, IReadOnlyList<RankingImitationSample> anchors)
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(anchors);
        if (anchors.Count == 0 || initial.FeatureCount != EconomyFeatureEncoder.Count || initial.MaskUpgradeContext)
        {
            throw new ArgumentException("Provide nonempty anchors for an active current-schema model.");
        }
        _initial = initial;
        _weights = initial.CopyWeights();
        _offset = _weights.Length - initial.HiddenUnits;
        _anchors = anchors.ToArray();
        foreach (var sample in _anchors)
        {
            if (sample.FeatureCount != initial.FeatureCount || Selected(initial, sample) != sample.Target)
            {
                throw new ArgumentException("Anchors must record the initial model's actual decisions.");
            }
            var activations = sample.Features.Select(vector =>
            {
                var hidden = new double[initial.HiddenUnits];
                DenseRankingNetwork.Score(_weights, initial.HiddenUnits, vector, hidden);
                return hidden;
            }).ToArray();
            for (int candidate = 0; candidate < activations.Length; candidate++)
            {
                if (candidate == sample.Target) continue;
                var direction = new double[initial.HiddenUnits];
                double norm = 0;
                double margin = 0;
                for (int index = 0; index < direction.Length; index++)
                {
                    direction[index] = activations[sample.Target][index] - activations[candidate][index];
                    norm += direction[index] * direction[index];
                    margin += _weights[_offset + index] * direction[index];
                }
                if (norm > 1e-20) _constraints.Add(new(direction, norm, Math.Max(0, margin * 0.5)));
            }
        }
    }

    /// <summary>Creates a candidate by bounded cyclic projection; the hidden representation is immutable.</summary>
    public NeuralEconomyModel CreateCandidate(IReadOnlyList<double> proposedOutput)
    {
        if (proposedOutput.Count != _initial.HiddenUnits || proposedOutput.Any(value => !double.IsFinite(value)))
        {
            throw new ArgumentException("Invalid output proposal.", nameof(proposedOutput));
        }
        double[] output = proposedOutput.Select(value => Math.Clamp(value, -100, 100)).ToArray();
        for (int pass = 0; pass < 64; pass++)
        {
            bool changed = false;
            foreach (var constraint in _constraints)
            {
                double deficit = constraint.Minimum - Dot(output, constraint.Direction);
                if (deficit <= 1e-10) continue;
                double correction = deficit / constraint.Norm;
                for (int index = 0; index < output.Length; index++)
                {
                    output[index] = Math.Clamp(output[index] + correction * constraint.Direction[index], -100, 100);
                }
                changed = true;
            }
            if (!changed) break;
        }
        double[] weights = (double[])_weights.Clone();
        output.CopyTo(weights, _offset);
        var model = new NeuralEconomyModel(_initial.HiddenUnits, weights, _initial.Seed);
        if (_constraints.Any(constraint => Dot(output, constraint.Direction) < constraint.Minimum - 1e-8) ||
            _anchors.Any(sample => Selected(model, sample) != sample.Target))
        {
            ProjectionFallbacks++;
            return _initial;
        }
        return model;
    }

    /// <summary>Uses the existing seeded elitist optimizer on output coordinates only.</summary>
    public (NeuralEconomyModel Model, double Fitness) Optimize(EconomyNetworkTrainingSettings settings,
        Func<NeuralEconomyModel, CancellationToken, double> evaluate, Action<EconomyTrainingProgress>? progress = null,
        Action<NeuralEconomyModel>? checkpoint = null, CancellationToken cancellationToken = default) =>
        RankingNetworkOptimizer.Optimize(_initial, settings, model => model.CopyWeights()[_offset..],
            weights => CreateCandidate(weights), evaluate, progress, checkpoint, cancellationToken);

    /// <summary>Computes a small deterministic scalar product.</summary>
    private static double Dot(IReadOnlyList<double> left, IReadOnlyList<double> right)
    {
        double total = 0;
        for (int index = 0; index < left.Count; index++) total += left[index] * right[index];
        return total;
    }

    /// <summary>Matches the live policy's first-candidate tie breaking.</summary>
    private static int Selected(NeuralEconomyModel model, RankingImitationSample sample)
    {
        int best = 0;
        double score = double.NegativeInfinity;
        for (int index = 0; index < sample.CandidateCount; index++)
        {
            double current = model.Score(sample.Features[index]);
            if (current > score) { best = index; score = current; }
        }
        return best;
    }

    /// <summary>One half-space preserving a recorded pairwise ranking margin.</summary>
    private sealed record Constraint(double[] Direction, double Norm, double Minimum);
}
