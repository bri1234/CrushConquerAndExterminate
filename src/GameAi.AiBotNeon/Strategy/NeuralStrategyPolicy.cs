using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Ranks feasible strategic packages using immutable learned weights.</summary>
public sealed class NeuralStrategyPolicy : IStrategyPolicy
{
    /// <summary>Converts softmax logits to the controller's score units: a ten-point margin equals a 0.1-logit improvement.</summary>
    public const double ScoreScale = 100;
    private readonly NeuralStrategyModel _model;

    /// <summary>Creates a scorer sharing immutable weights without retaining mutable inference state.</summary>
    public NeuralStrategyPolicy(NeuralStrategyModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        _model = model;
    }

    /// <inheritdoc/>
    public double Score(StrategyObservation observation, EconomyDefinitions definitions, StrategyPlan candidate)
    {
        return ScoreScale * _model.Score(StrategyCandidateEncoder.Encode(observation, definitions, candidate));
    }
}
