namespace GameAi.EconomyModel;

/// <summary>Imitates the reference policy, then improves weights by seeded elitist mutation and episode evaluation.</summary>
public static class EconomyNetworkTrainer
{
    /// <summary>Uses only the supplied training set; parallel workers own their policies and environments.</summary>
    public static EconomyNetworkTrainingResult Train(IReadOnlyList<EconomyLearningEpisode> training,
        EconomyNetworkTrainingSettings settings, Action<EconomyTrainingProgress>? progress = null,
        Action<NeuralEconomyModel>? checkpoint = null, CancellationToken cancellationToken = default)
    {
        settings.Validate();
        if (training.Count == 0 || training.Select(episode => episode.Name).Distinct(StringComparer.Ordinal).Count() != training.Count)
        {
            throw new ArgumentException("Training episodes must be nonempty and uniquely named.", nameof(training));
        }
        var history = new List<EconomyTrainingProgress>();

        /// <summary>Records training-only diagnostics in stable iteration order.</summary>
        void Report(EconomyTrainingProgress update)
        {
            history.Add(update);
            progress?.Invoke(update);
        }

        var samples = EconomyImitationSample.Collect(training, cancellationToken);
        var imitation = EconomyImitationTrainer.Train(samples, settings, Report, cancellationToken);
        var optimized = EconomyNetworkOptimizer.Optimize(imitation.Model, settings,
            (model, token) => Fitness(model, training, token), Report, checkpoint, cancellationToken);
        var best = optimized.Model;
        double fitness = optimized.Fitness;
        return new(best, imitation.Model, samples.Count, imitation.InitialLoss, imitation.FinalLoss, fitness, history.AsReadOnly());
    }

    /// <summary>Averages independent training episodes in fixed order and rejects invalid candidate execution.</summary>
    private static double Fitness(NeuralEconomyModel model, IReadOnlyList<EconomyLearningEpisode> episodes, CancellationToken cancellationToken)
    {
        double sum = 0;
        foreach (var episode in episodes)
        {
            var result = EconomyPolicyEvaluator.Evaluate(episode, new NeuralEconomyPolicy(model), cancellationToken);
            if (result.Rejections != 0)
            {
                throw new InvalidOperationException("A neural action candidate was rejected by the environment.");
            }
            sum += result.Fitness;
        }
        return sum / episodes.Count;
    }

}
