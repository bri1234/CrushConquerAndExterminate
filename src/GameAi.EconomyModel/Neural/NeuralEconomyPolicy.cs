namespace GameAi.EconomyModel;

/// <summary>Ranks the shared feasible action shortlist with a trained network, independently of bot identity.</summary>
public sealed class NeuralEconomyPolicy : IEconomyDecisionPolicy
{
    private readonly NeuralEconomyModel _model;

    /// <summary>Shares immutable model weights; use a separate policy instance per episode or live player.</summary>
    public NeuralEconomyPolicy(NeuralEconomyModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        _model = model;
    }

    /// <summary>Selects the highest score with stable candidate-order tie-breaking; no teacher is consulted.</summary>
    public EconomyDecision Decide(EconomyDecisionContext context)
        => Decide(context, EconomyActionCandidates.Create(context, _model.IsLegacy));

    /// <summary>Ranks a host-filtered shortlist; the host must retain waiting and validate live feasibility.</summary>
    public EconomyDecision Decide(EconomyDecisionContext context, IReadOnlyList<EconomyActionCandidate> candidates,
        Func<EconomyActionCandidate, double>? correction = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0 || candidates[0].Action is not null)
        {
            throw new ArgumentException("The shortlist must begin with waiting.", nameof(candidates));
        }
        int best = 0;
        double bestScore = double.NegativeInfinity;
        for (int i = 0; i < candidates.Count; i++)
        {
            double score = _model.Score(EconomyFeatureEncoder.Encode(context, candidates[i], _model.FeatureCount));
            if (correction is not null)
            {
                double adjustment = correction(candidates[i]);
                if (!double.IsFinite(adjustment) || Math.Abs(adjustment) > 0.5) throw new ArgumentException("Invalid bounded economy correction.", nameof(correction));
                score += adjustment;
            }
            if (score > bestScore)
            {
                best = i;
                bestScore = score;
            }
        }
        return candidates[best].Decide();
    }
}
