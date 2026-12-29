namespace GameAi.EconomyModel;

/// <summary>Detached candidate feature vectors and the teacher's selected candidate index.</summary>
public sealed class EconomyImitationSample
{
    internal double[][] Features { get; }
    public int Target { get; }
    /// <summary>Marks a teacher correction disagreeing with the actor; this is training metadata, never an input.</summary>
    public bool IsDisagreement { get; }
    public int CandidateCount => Features.Length;

    /// <summary>Classifies the teacher action for training-distribution diagnostics.</summary>
    public string ActionCategory => Features[Target][14] > 0 ? "wait" :
        Features[Target][26] > 0 ? "extractor" : Features[Target][25] > 0 ? "tanker" :
        Features[Target][27] > 0 ? "station" : Features[Target][17] > 0 ? "upgrade" : "production";

    /// <summary>Captures and validates a nontrivial ranking example.</summary>
    public EconomyImitationSample(IEnumerable<double[]> features, int target, bool isDisagreement = false)
    {
        Features = features.Select(vector => (double[])vector.Clone()).ToArray();
        if (Features.Length < 2 || target < 0 || target >= Features.Length || Features.Any(vector =>
            vector.Length != EconomyFeatureEncoder.Count || vector.Any(value => !double.IsFinite(value) || value is < -1 or > 1)))
        {
            throw new ArgumentException("Invalid candidate features or target.");
        }
        Target = target;
        IsDisagreement = isDisagreement;
    }

    /// <summary>Collects teacher decisions exclusively from supplied training episodes using the shared encoder.</summary>
    public static IReadOnlyList<EconomyImitationSample> Collect(IEnumerable<EconomyLearningEpisode> episodes,
        CancellationToken cancellationToken = default)
    {
        var samples = new List<EconomyImitationSample>();
        foreach (var episode in episodes)
        {
            var environment = new EconomyTrainingEnvironment(episode.Definitions, maximumActions: 1);
            var teacher = new ReferenceEconomyPolicy();
            var step = environment.Reset(episode.Scenario, episode.Demand, episode.Constraints);
            while (!step.IsTruncated)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var decision = teacher.Decide(step.Context);
                var candidates = EconomyActionCandidates.Create(step.Context);
                int target = -1;
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (candidates[i].Action == decision.Actions.FirstOrDefault()?.Action)
                    {
                        target = i;
                        break;
                    }
                }
                if (target < 0)
                {
                    throw new InvalidOperationException("The candidate set must contain the reference action.");
                }
                if (candidates.Count > 1)
                {
                    samples.Add(new(candidates.Select(candidate => EconomyFeatureEncoder.Encode(step.Context, candidate)), target));
                }
                step = environment.Step(decision, cancellationToken);
                if (step.Context.Feedback.Any(feedback => feedback.Status != EconomyActionStatus.Accepted))
                {
                    throw new InvalidOperationException("A reference demonstration was rejected by the environment.");
                }
            }
        }
        return samples.AsReadOnly();
    }
}
