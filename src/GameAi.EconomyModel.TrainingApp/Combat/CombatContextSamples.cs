using GameAi.AiBotNeon.Combat;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.TrainingApp.Combat;

/// <summary>Adds explicitly counterfactual temporal contexts to training-only real-engine alternatives.</summary>
internal static class CombatContextSamples
{
    /// <summary>Varies recent losses and sighting confidence without inventing command legality or using final-test observations.</summary>
    internal static IReadOnlyList<RankingImitationSample> Augment(IReadOnlyList<RankingImitationSample> actual, int seed)
    {
        var random = new Random(seed);
        var result = new List<RankingImitationSample>();
        var candidates = actual.Where(sample => sample.CopyFeatures().Any(f => f[(int)CombatAction.AttackUnit] == 1)).ToArray();
        random.Shuffle(candidates);
        foreach (var sample in candidates.Take(256))
        {
            double damage = random.NextDouble() * 0.6, losses = random.NextDouble() * 0.5;
            var choices = sample.CopyFeatures().Select(features =>
            {
                var copy = (double[])features.Clone();
                copy[CombatFeatures.RecentDamage] = damage;
                copy[CombatFeatures.RecentLosses] = losses;
                var action = (CombatAction)Array.IndexOf(copy, 1.0, 0, 7);
                if (action == CombatAction.Move) copy[CombatFeatures.ContactConfidence] = random.NextDouble();
                return new CombatChoice(action, null, FixedVector2.FromPixels(0, 0), copy);
            }).ToArray();
            result.Add(new(choices.Select(choice => choice.Features), CombatTeacher.Select(choices)));
        }
        return result;
    }
}
