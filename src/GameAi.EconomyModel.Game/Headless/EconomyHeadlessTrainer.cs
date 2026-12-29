using System.Diagnostics;

namespace GameAi.EconomyModel.Game;

/// <summary>Fits reference demonstrations and selects improved weights exclusively through real headless training matches.</summary>
public sealed class EconomyHeadlessTrainer(EconomyHeadlessEvaluator evaluator)
{
    /// <summary>Collects isolated reference trajectories, then applies backpropagation and full-game weight optimization.</summary>
    public EconomyNetworkTrainingResult Train(IReadOnlyList<EconomyHeadlessEpisode> training,
        IReadOnlyDictionary<GameCoreLib.SpriteFiles.GameSpriteFaction, EconomyDefinitions> definitions,
        EconomyNetworkTrainingSettings settings, Action<EconomyTrainingProgress>? progress = null,
        Action<NeuralEconomyModel>? checkpoint = null, Action<EconomyHeadlessEvaluation>? referenceCompleted = null,
        CancellationToken cancellationToken = default, IReadOnlyList<EconomyHeadlessEpisode>? validation = null,
        Func<IReadOnlyList<EconomyHeadlessEvaluation>, bool>? validationAcceptance = null)
    {
        settings.Validate();
        if (training.Count == 0 || training.Select(episode => episode.Name).Distinct().Count() != training.Count)
        {
            throw new ArgumentException("Training episodes must be nonempty and uniquely named.", nameof(training));
        }
        validation ??= [];
        if (validation.Select(episode => episode.Name).Distinct().Count() != validation.Count ||
            training.Select(episode => episode.Name).Intersect(validation.Select(episode => episode.Name)).Any() ||
            training.Select(episode => episode.Seed).Intersect(validation.Select(episode => episode.Seed)).Any())
        {
            throw new ArgumentException("Training and validation must have disjoint names and seeds.");
        }
        if (validationAcceptance is not null && validation.Count == 0)
        {
            throw new ArgumentException("Validation screening requires validation episodes.", nameof(validation));
        }
        var history = new List<EconomyTrainingProgress>();

        /// <summary>Records ordered optimization progress independently of parallel match completion.</summary>
        void Report(EconomyTrainingProgress update)
        {
            history.Add(update);
            progress?.Invoke(update);
        }

        var samples = new List<EconomyImitationSample>[training.Count];
        var reports = new EconomyHeadlessEvaluation[training.Count];
        var timer = Stopwatch.StartNew();
        Parallel.For(0, training.Count, new ParallelOptions
        {
            MaxDegreeOfParallelism = settings.Workers, CancellationToken = cancellationToken,
        }, index =>
        {
            samples[index] = [];
            var episode = training[index];
            reports[index] = evaluator.Evaluate(episode, definitions[episode.Faction], demonstrations: samples[index], cancellationToken: cancellationToken);
            referenceCompleted?.Invoke(reports[index]);
        });
        Report(new("reference-seconds", training.Count, timer.Elapsed.TotalSeconds));
        for (int index = 0; index < training.Count; index++)
        {
            ReportSamples(training[index], samples[index], 0);
            if (settings.BalanceActions)
            {
                samples[index] = EconomyImitationSampling.Balance(samples[index], unchecked(settings.Seed + index)).ToList();
            }
        }
        var collected = samples.SelectMany(sample => sample).ToList();
        var imitation = EconomyImitationTrainer.Train(collected, settings, Report, cancellationToken);
        int trainingMatches = training.Count;
        int validationMatches = 0;
        NeuralEconomyModel selected = imitation.Model;
        double validationFitness = double.NegativeInfinity;
        bool selectedAccepted = false;
        if (settings.CorrectionPasses > 0)
        {
            Select(imitation.Model);
        }
        for (int pass = 0; pass < settings.CorrectionPasses; pass++)
        {
            var corrections = new List<EconomyImitationSample>();
            foreach (var episode in training)
            {
                var episodeCorrections = new List<EconomyImitationSample>();
                evaluator.Evaluate(episode, definitions[episode.Faction], imitation.Model,
                    cancellationToken: cancellationToken, corrections: episodeCorrections);
                ReportSamples(episode, episodeCorrections, pass + 1);
                corrections.AddRange(settings.BalanceActions
                    ? EconomyImitationSampling.Balance(episodeCorrections, unchecked(settings.Seed + trainingMatches))
                    : settings.FocusCorrections
                        ? EconomyImitationSampling.Focus(episodeCorrections, unchecked(settings.Seed + trainingMatches))
                        : episodeCorrections);
                trainingMatches++;
            }
            collected.AddRange(corrections);
            Report(new("correction-samples", pass + 1, corrections.Count));
            // Fit only training observations, including states reached after the actor's own mistakes.
            imitation = EconomyImitationTrainer.Train(collected, settings, Report, cancellationToken);
            Select(imitation.Model);
        }
        bool skipInitialSelection = settings.CorrectionPasses > 0;
        var optimized = EconomyNetworkOptimizer.Optimize(validation.Count > 0 ? selected : imitation.Model, settings, Fitness, Report, SelectOptimized, cancellationToken);
        if (validation.Count == 0)
        {
            selected = optimized.Model;
        }
        double trainingFitness = ReferenceEquals(selected, optimized.Model) ? optimized.Fitness : Fitness(selected, cancellationToken);
        return new(selected, imitation.Model, collected.Count, imitation.InitialLoss, imitation.FinalLoss,
            trainingFitness, history.AsReadOnly())
        {
            TrainingMatches = trainingMatches, ValidationMatches = validationMatches,
            ValidationAccepted = validationAcceptance is null ? null : selectedAccepted,
        };

        /// <summary>Counts teacher choices by episode and pass without changing fitting or actor commands.</summary>
        void ReportSamples(EconomyHeadlessEpisode episode, IReadOnlyList<EconomyImitationSample> examples, int pass)
        {
            Report(new($"disagreements/{episode.Name}", pass, examples.Count(sample => sample.IsDisagreement)));
            foreach (var group in examples.GroupBy(sample => sample.ActionCategory))
            {
                Report(new($"samples/{episode.Faction}/{episode.Category}/{episode.Name}/{group.Key}", pass, group.Count()));
            }
        }

        /// <summary>Avoids assessing the final correction checkpoint twice before the first mutation.</summary>
        void SelectOptimized(NeuralEconomyModel candidate)
        {
            if (skipInitialSelection)
            {
                skipInitialSelection = false;
                return;
            }
            Select(candidate);
        }

        /// <summary>Selects checkpoints on validation only; untouched final tests are never supplied to this trainer.</summary>
        void Select(NeuralEconomyModel candidate)
        {
            if (validation.Count == 0)
            {
                checkpoint?.Invoke(candidate);
                return;
            }
            var outcomes = validation.Select(episode => evaluator.Evaluate(episode, definitions[episode.Faction], candidate,
                cancellationToken: cancellationToken)).ToArray();
            double score = outcomes.Average(result => result.Evaluation.Fitness);
            bool accepted = validationAcceptance?.Invoke(outcomes) ?? true;
            Report(new("validation-eligible", validationMatches / validation.Count, accepted ? 1 : 0));
            validationMatches += validation.Count;
            Report(new("validation-fitness", history.Count(update => update.Phase == "validation-fitness"), score));
            if (accepted && !selectedAccepted || accepted == selectedAccepted && score > validationFitness)
            {
                validationFitness = score;
                selectedAccepted = accepted;
                selected = candidate;
                checkpoint?.Invoke(selected);
            }
        }

        /// <summary>Averages only supplied training cases; each candidate owns independent games and policy state.</summary>
        double Fitness(NeuralEconomyModel model, CancellationToken token)
        {
            double sum = 0;
            foreach (var episode in training)
            {
                var result = evaluator.Evaluate(episode, definitions[episode.Faction], model, cancellationToken: token);
                // Live failures are measurable outcomes rather than simulator assertion failures.
                Interlocked.Increment(ref trainingMatches);
                sum += result.Evaluation.Fitness;
            }
            return sum / training.Count;
        }
    }
}
