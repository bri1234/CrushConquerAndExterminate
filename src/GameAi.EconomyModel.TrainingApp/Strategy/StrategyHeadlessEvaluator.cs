using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameCoreLib.Headless;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Evaluates strategy against externally fixed objectives while retaining identical economic weights.</summary>
internal sealed class StrategyHeadlessEvaluator(EconomyHeadlessPlayerAiFactory factory, NeuralEconomyModel economyModel)
{
    /// <summary>Runs actual Neon managers; scripted phases affect scoring only and never publish policy demand.</summary>
    internal EconomyHeadlessEvaluation Evaluate(EconomyHeadlessEpisode episode, EconomyDefinitions definitions,
        NeuralStrategyModel? model = null, List<RankingImitationSample>? demonstrations = null,
        CancellationToken cancellationToken = default, bool captureTimeline = false, List<StrategyDecisionSample>? decisions = null,
        List<StrategyExecutionIssue>? executionIssues = null, IMatchObserver? observer = null)
    {
        if (model is not null && demonstrations is not null)
        {
            throw new ArgumentException("Strategy demonstrations require the reference controller.");
        }
        return new EconomyHeadlessEvaluator(factory).Evaluate(episode, definitions, cancellationToken: cancellationToken,
            captureTimeline: captureTimeline, playerFactory: setup =>
                new StrategyHeadlessPlayerAi(setup, definitions, episode.DecisionIntervalTicks, economyModel, model, demonstrations, decisions, executionIssues),
            observer: observer);
    }
}
