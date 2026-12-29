namespace GameAi.EconomyModel;

/// <summary>Shared deterministic elitist mutation with isolated, optionally parallel episode evaluation.</summary>
public static class RankingNetworkOptimizer
{
    /// <summary>Creates mutations serially, evaluates independently and retains incumbents on ties.</summary>
    public static (T Model, double Fitness) Optimize<T>(T initial, EconomyNetworkTrainingSettings settings,
        Func<T, double[]> copyWeights, Func<double[], T> createModel, Func<T, CancellationToken, double> evaluate,
        Action<EconomyTrainingProgress>? progress = null, Action<T>? checkpoint = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(copyWeights);
        ArgumentNullException.ThrowIfNull(createModel);
        ArgumentNullException.ThrowIfNull(evaluate);
        settings.Validate();
        var best = initial;
        double fitness = Score(best);
        progress?.Invoke(new("episode-fitness", 0, fitness));
        checkpoint?.Invoke(best);
        var random = new Random(settings.Seed);
        for (int generation = 0; generation < settings.Generations; generation++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidates = new T[settings.Population];
            var scores = new double[candidates.Length];
            double scale = settings.MutationScale / Math.Sqrt(1 + generation * 0.25);
            for (int c = 0; c < candidates.Length; c++)
            {
                double[] weights = copyWeights(best);
                for (int i = 0; i < weights.Length; i++)
                {
                    double gaussian = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
                    weights[i] = Math.Clamp(weights[i] + gaussian * scale, -100, 100);
                }
                candidates[c] = createModel(weights);
            }
            Parallel.For(0, candidates.Length, new ParallelOptions
            {
                MaxDegreeOfParallelism = settings.Workers, CancellationToken = cancellationToken,
            }, index => scores[index] = Score(candidates[index]));
            for (int c = 0; c < candidates.Length; c++)
            {
                if (scores[c] > fitness)
                {
                    best = candidates[c];
                    fitness = scores[c];
                }
            }
            progress?.Invoke(new("episode-fitness", generation + 1, fitness));
            checkpoint?.Invoke(best);
        }
        return (best, fitness);

        /// <summary>Rejects nonfinite evaluator results before selection.</summary>
        double Score(T model)
        {
            cancellationToken.ThrowIfCancellationRequested();
            double value = evaluate(model, cancellationToken);
            return double.IsFinite(value) ? value : throw new InvalidOperationException("Episode fitness must be finite.");
        }
    }
}
