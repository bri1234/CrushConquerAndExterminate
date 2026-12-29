using GameAi.AiBotNeon.Strategy;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Balances represented training strategies without inventing labels for unobserved situations.</summary>
internal static class StrategyDemonstrations
{
    /// <summary>Caps distinct examples per strategy and oversamples smaller groups deterministically.</summary>
    internal static IReadOnlyList<RankingImitationSample> Balance(IReadOnlyList<RankingImitationSample> samples, int limit, int seed)
    {
        if (samples.Count == 0 || limit < 1)
        {
            throw new ArgumentException("Strategy balancing requires examples and a positive limit.");
        }
        var random = new Random(seed);
        var groups = samples.GroupBy(Kind).OrderBy(group => group.Key).Select(group =>
        {
            var examples = group.ToArray();
            random.Shuffle(examples);
            return examples.Take(limit).ToArray();
        }).ToArray();
        int count = groups.Max(group => group.Length);
        var result = new List<RankingImitationSample>(count * groups.Length);
        foreach (var group in groups)
        {
            for (int index = 0; index < count; index++)
            {
                result.Add(group[index % group.Length]);
            }
        }
        return result.AsReadOnly();
    }

    /// <summary>Reports counts and imitation accuracy separately for every strategy, including absent labels.</summary>
    internal static IReadOnlyList<StrategyImitationResult> Describe(IReadOnlyList<RankingImitationSample> original,
        IReadOnlyList<RankingImitationSample> fitted, NeuralStrategyModel model) => Enum.GetValues<StrategyKind>().Select(kind =>
        {
            var group = original.Where(sample => Kind(sample) == kind).ToArray();
            int correct = group.Count(sample =>
            {
                var features = sample.CopyFeatures();
                int selected = Enumerable.Range(0, features.Length).MaxBy(index => model.Score(features[index]));
                return selected == sample.Target;
            });
            return new StrategyImitationResult(kind, group.Length, fitted.Count(sample => Kind(sample) == kind),
                group.Length == 0 ? null : (double)correct / group.Length);
        }).ToArray();

    /// <summary>Reads the teacher-selected package indicator from a strategy demonstration.</summary>
    internal static StrategyKind Kind(RankingImitationSample sample)
    {
        if (sample.FeatureCount != StrategyCandidateEncoder.Count)
        {
            throw new ArgumentException("Strategy demonstrations require the current candidate encoder.");
        }
        double[] selected = sample.CopyFeatures()[sample.Target];
        int index = Array.FindIndex(selected, StrategyFeatureEncoder.Count, 7, value => value == 1);
        var indicators = selected.Skip(StrategyFeatureEncoder.Count).Take(7).ToArray();
        if (index < 0 || indicators.Any(value => value is not (0 or 1)) || indicators.Sum() != 1)
        {
            throw new ArgumentException("Missing or ambiguous selected strategy indicator.");
        }
        return (StrategyKind)(index - StrategyFeatureEncoder.Count);
    }
}

/// <summary>Training-only class coverage and accuracy; missing strategies remain explicit.</summary>
internal sealed record StrategyImitationResult(StrategyKind Kind, int ObservedSamples, int FittingSamples, double? Accuracy);
