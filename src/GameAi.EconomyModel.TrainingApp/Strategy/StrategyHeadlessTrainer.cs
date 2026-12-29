using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Collects live teacher demonstrations, imitates rankings and selects mutated checkpoints on validation.</summary>
internal static class StrategyHeadlessTrainer
{
    /// <summary>Uses training cases for fitting and disjoint validation cases for selection; final tests are absent.</summary>
    internal static StrategyTrainingResult Train(StrategyHeadlessEvaluator evaluator,
        IReadOnlyDictionary<GameSpriteFaction, EconomyDefinitions> definitions, EconomyHeadlessEpisode[] training,
        EconomyHeadlessEpisode[] validation, EconomyNetworkTrainingSettings settings,
        Action<EconomyTrainingProgress>? progress = null, Action<NeuralStrategyModel>? checkpoint = null,
        CancellationToken cancellationToken = default, int maximumSamplesPerStrategy = 128, StrategyTrainingBudget? budget = null)
    {
        settings.Validate();
        if (training.Length == 0 || validation.Length == 0 || training.Concat(validation).Select(episode => episode.Seed).Distinct().Count() != training.Length + validation.Length ||
            training.Concat(validation).Select(episode => episode.Name).Distinct(StringComparer.Ordinal).Count() != training.Length + validation.Length)
        {
            throw new ArgumentException("Strategy fitting requires nonempty disjoint training and validation cases.");
        }
        var samples = new List<RankingImitationSample>();
        int trainingMatches = 0, validationMatches = 0;
        foreach (var episode in training)
        {
            budget?.StartMatch();
            evaluator.Evaluate(episode, definitions[episode.Faction], demonstrations: samples, cancellationToken: cancellationToken);
            trainingMatches++;
        }
        var examples = StrategyDemonstrations.Balance(samples, maximumSamplesPerStrategy, settings.Seed);
        var fitted = RankingImitationTrainer.Train(examples, StrategyCandidateEncoder.Count, settings, progress, cancellationToken);
        var imitation = new NeuralStrategyModel(settings.HiddenUnits, fitted.Weights, settings.Seed);
        var selected = imitation;
        double selectedValidation = double.NegativeInfinity;
        var optimized = RankingNetworkOptimizer.Optimize(imitation, settings, model => model.CopyWeights(),
            weights => new NeuralStrategyModel(settings.HiddenUnits, weights, settings.Seed),
            (model, token) => Fitness(model, training, false, token), progress, candidate =>
            {
                double score = Fitness(candidate, validation, true, cancellationToken);
                progress?.Invoke(new("validation-fitness", validationMatches / validation.Length, score));
                if (score > selectedValidation)
                {
                    selected = candidate;
                    selectedValidation = score;
                    checkpoint?.Invoke(selected);
                }
            }, cancellationToken);
        double selectedTraining = ReferenceEquals(selected, optimized.Model) ? optimized.Fitness : Fitness(selected, training, false, cancellationToken);
        return new(selected, imitation, samples.AsReadOnly(), fitted.InitialLoss, fitted.FinalLoss,
            selectedTraining, selectedValidation, trainingMatches, validationMatches)
        {
            Imitation = StrategyDemonstrations.Describe(samples, examples, imitation),
        };

        /// <summary>Evaluates isolated real games in a fixed episode order and records exact rollout counts.</summary>
        double Fitness(NeuralStrategyModel model, EconomyHeadlessEpisode[] episodes, bool heldOut, CancellationToken token)
        {
            double total = 0;
            foreach (var episode in episodes)
            {
                budget?.StartMatch();
                var result = evaluator.Evaluate(episode, definitions[episode.Faction], model, cancellationToken: token);
                if (heldOut)
                {
                    Interlocked.Increment(ref validationMatches);
                }
                else
                {
                    Interlocked.Increment(ref trainingMatches);
                }
                total += result.Evaluation.Fitness;
            }
            return total / episodes.Length;
        }
    }
}
