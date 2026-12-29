using GameAi.AiBotNeon.Strategy;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Selected and imitation checkpoints with training-only examples and measured rollout counts.</summary>
internal sealed record StrategyTrainingResult(NeuralStrategyModel Model, NeuralStrategyModel ImitationModel,
    IReadOnlyList<RankingImitationSample> Demonstrations, double InitialLoss, double FinalLoss,
    double TrainingFitness, double ValidationFitness, int TrainingMatches, int ValidationMatches)
{
    /// <summary>Gets observed/fitting counts and training-only imitation accuracy for every strategy.</summary>
    public IReadOnlyList<StrategyImitationResult> Imitation { get; init; } = [];
}
