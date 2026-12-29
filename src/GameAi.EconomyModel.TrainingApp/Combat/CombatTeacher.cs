using GameAi.AiBotNeon.Combat;

namespace GameAi.EconomyModel.TrainingApp.Combat;

/// <summary>Offline demonstrations only; sees exactly the actor's legal alternatives and features.</summary>
internal static class CombatTeacher
{
    /// <summary>Labels a group alternative without access to hidden enemies or future outcomes.</summary>
    internal static int Select(IReadOnlyList<CombatChoice> choices)
    {
        int selected = Enumerable.Range(0, choices.Count).MaxBy(index => Score(choices[index]));
        var best = choices[selected];
        for (int i = 0; i < choices.Count; i++)
            if (choices[i].ContinuedAction == best.Action && choices[i].Target == best.Target && best.Features[CombatFeatures.SameOrder] == 1)
                return i;
        return selected;
    }

    /// <summary>Provides initial tactical demonstrations; this scorer is never deployed.</summary>
    private static double Score(CombatChoice choice)
    {
        var f = choice.Features;
        return choice.Action switch
        {
            CombatAction.Retreat => f[CombatFeatures.NearbyEnemyShare] > 0.58 ||
                f[CombatFeatures.RecentDamage] > 0.12 && f[CombatFeatures.LocalPowerShare] < 0.55
                ? 200 - 100 * f[CombatFeatures.DestinationPressure] - 10 * f[CombatFeatures.TravelDistance] : -30,
            CombatAction.Defend => f[CombatFeatures.ThreatensHome] > 0 && f[CombatFeatures.LocalPowerShare] > 0.45 ? 100 - f[CombatFeatures.TravelDistance] * 30 : -20,
            CombatAction.AttackUnit or CombatAction.AttackStructure => f[CombatFeatures.LocalPowerShare] > 0.52
                ? 50 - f[CombatFeatures.TravelDistance] * 30 + f[CombatFeatures.TargetPowerShare] * 5 +
                    (f[CombatFeatures.TargetValue] * 8 + f[CombatFeatures.EconomicTarget] * 8) *
                    (1 - Math.Min(1, f[CombatFeatures.DestinationPressure] * 5)) : -20,
            CombatAction.Move => f[CombatFeatures.LocalPowerShare] > 0.48 && f[CombatFeatures.TravelDistance] > 0.15 && f[CombatFeatures.GroupSpread] > 0.15
                ? 60 - f[CombatFeatures.TravelDistance] * 30 - 10 * (1 - f[CombatFeatures.ContactConfidence]) : -25,
            CombatAction.Gather => 0,
            _ => -10,
        };
    }
}
