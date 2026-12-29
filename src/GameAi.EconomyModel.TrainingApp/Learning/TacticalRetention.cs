using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.Combat;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>One linear inequality on the output layer of a frozen encoder.</summary>
internal sealed record RankingFloor(double[] Difference, double Minimum);

/// <summary>Protects only action rankings observed during successful development exercises.</summary>
internal static class TacticalRetention
{
    /// <summary>Collects decisions from the embedded policy with training seeds, without calling the scripted teacher.</summary>
    internal static Preference[] Collect(string path, NeonModelBundle source, CancellationToken token)
    {
        var schedule = (from kind in new[] { "attack", "defense", "retreat", "ambush" }
                        from faction in Factions
                        from repetition in Enumerable.Range(0, 3)
                        select (kind, faction)).Select((x, i) =>
            (Episode: new CombatEpisode(x.kind, x.faction, 7400000 + i, 600, 0), Scenario: new CombatScenario())).ToArray();

        var results = schedule.AsParallel().AsOrdered().WithDegreeOfParallelism(4).WithCancellation(token).Select(item =>
        {
            var examples = new List<Preference>();
            var result = item.Scenario.Run(item.Episode, source.CombatModel!, source, false, null, token,
                (menu, selected) =>
                {
                    var best = menu[selected];
                    foreach (var other in menu.Where(c => c.Action != best.Action))
                        examples.Add(new(best.Features, other.Features, 1));
                });
            if (result.Match.AiFailures.Count != 0 || result.RejectedCommands != 0)
                throw new InvalidDataException("Unsafe rehearsal.");
            return (item.Episode, result.Passed, examples);
        }).ToArray();

        var pairs = results.Where(r => r.Passed).SelectMany(r => r.examples)
            .DistinctBy(p => ExperienceStore.Digest(new { p.First, p.Second })).ToArray();
        Write(path, "rehearsal.json", new { Comparisons = pairs.Length,
            Cases = results.Select(r => new { r.Episode, r.Passed, Comparisons = r.examples.Count }) });
        if (results.GroupBy(r => (r.Episode.Kind, r.Episode.Faction)).Any(g => !g.Any(r => r.Passed && r.examples.Count > 0)))
            throw new InvalidDataException("Missing successful rehearsal for a faction or exercise.");
        return pairs;
    }

    /// <summary>Keep a small positive fraction of each positive reference margin against competing action types.</summary>
    internal static RankingFloor[] Floors(double[] start, int width, Preference[] pairs)
    {
        var constraints = new List<RankingFloor>();
        foreach (var pair in pairs)
        {
            var a = new double[width];
            var b = new double[width];
            double margin = DenseRankingNetwork.Score(start, width, pair.First, a) -
                DenseRankingNetwork.Score(start, width, pair.Second, b);
            if (margin <= 1e-6) continue;
            for (int i = 0; i < width; i++) a[i] -= b[i];
            constraints.Add(new(a, margin * .05));
        }
        return constraints.ToArray();
    }

    /// <summary>Projects the learned output weights onto the observed ranking constraints. Never changes the encoder.</summary>
    internal static double[] Protect(double[] learned, double[] start, RankingFloor[] floors, CancellationToken token)
    {
        if (floors.Length == 0) throw new InvalidDataException("Empty rehearsal.");
        var result = learned.ToArray();
        for (int pass = 0; pass < 48; pass++)
        {
            token.ThrowIfCancellationRequested();
            if (!Rehearse(result, floors)) break;
        }

        // If constraints still interact, the reference is a known feasible endpoint.
        double blend = 0;
        foreach (var floor in floors)
        {
            double current = Margin(result, floor);
            if (current < floor.Minimum)
                blend = Math.Max(blend, (floor.Minimum - current) / (Margin(start, floor) - current));
        }
        for (int i = result.Length - floors[0].Difference.Length; i < result.Length; i++)
            result[i] += blend * (start[i] - result[i]);
        if (result.Any(w => !double.IsFinite(w)) || floors.Any(f => Margin(result, f) < f.Minimum - 1e-8))
            throw new InvalidDataException("Unable to preserve rehearsal rankings.");
        return result;
    }

    /// <summary>Corrects each violated comparison once between training epochs.</summary>
    internal static bool Rehearse(double[] weights, RankingFloor[] floors)
    {
        bool changed = false;
        foreach (var floor in floors)
        {
            double gap = floor.Minimum - Margin(weights, floor);
            if (gap <= 1e-9) continue;
            var delta = floor.Difference;
            double step = gap / delta.Sum(x => x * x);
            for (int i = 0; i < delta.Length; i++) weights[weights.Length - delta.Length + i] += step * delta[i];
            changed = true;
        }
        return changed;
    }

    /// <summary>Computes a score difference using cached hidden activation differences.</summary>
    internal static double Margin(double[] weights, RankingFloor floor)
    {
        double value = 0;
        var delta = floor.Difference;
        for (int i = 0; i < delta.Length; i++) value += weights[weights.Length - delta.Length + i] * delta[i];
        return value;
    }
}
