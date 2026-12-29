using GameAi.EconomyModel.Game;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Pairs real outcomes and observed strategy decisions under one externally fixed task.</summary>
internal sealed record StrategyComparison(string Split, EconomyHeadlessEpisode Episode,
    EconomyHeadlessEvaluation Reference, EconomyHeadlessEvaluation Neural,
    IReadOnlyList<StrategyDecisionSample> ReferenceDecisions, IReadOnlyList<StrategyDecisionSample> NeuralDecisions)
{
    /// <summary>Gets reference command admission and effect failures with their original reasons.</summary>
    public IReadOnlyList<StrategyExecutionIssue> ReferenceExecutionIssues { get; init; } = [];
    /// <summary>Gets neural command admission and effect failures with their original reasons.</summary>
    public IReadOnlyList<StrategyExecutionIssue> NeuralExecutionIssues { get; init; } = [];
}
