namespace GameAi.EconomyModel;

/// <summary>Resamples action groups with square-root frequency while preserving the episode sample budget.</summary>
public static class EconomyImitationSampling
{
    /// <summary>Preserves the sample budget while emphasizing both spending and waiting disagreements.</summary>
    public static IReadOnlyList<EconomyImitationSample> Focus(IReadOnlyList<EconomyImitationSample> samples, int seed)
    {
        var disagreements = samples.Where(sample => sample.IsDisagreement).ToArray();
        var agreements = samples.Where(sample => !sample.IsDisagreement).ToArray();
        if (disagreements.Length == 0 || agreements.Length == 0) return samples.ToArray();
        double probability = 4.0 * disagreements.Length / (4.0 * disagreements.Length + agreements.Length);
        var random = new Random(seed);
        var result = new EconomyImitationSample[samples.Count];
        for (int index = 0; index < result.Length; index++)
        {
            var group = random.NextDouble() < probability ? disagreements : agreements;
            result[index] = group[random.Next(group.Length)];
        }
        return Array.AsReadOnly(result);
    }

    /// <summary>Deterministically increases rare-action coverage without changing labels or feature vectors.</summary>
    public static IReadOnlyList<EconomyImitationSample> Balance(IReadOnlyList<EconomyImitationSample> samples, int seed)
    {
        if (samples.Count == 0)
        {
            return [];
        }
        var groups = samples.GroupBy(sample => sample.ActionCategory).OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.ToArray()).ToArray();
        double total = groups.Sum(group => Math.Sqrt(group.Length));
        var random = new Random(seed);
        var result = new List<EconomyImitationSample>(samples.Count);
        for (int index = 0; index < samples.Count; index++)
        {
            double choice = random.NextDouble() * total;
            var selected = groups[^1];
            foreach (var group in groups)
            {
                choice -= Math.Sqrt(group.Length);
                if (choice <= 0)
                {
                    selected = group;
                    break;
                }
            }
            result.Add(selected[random.Next(selected.Length)]);
        }
        return result.AsReadOnly();
    }
}
