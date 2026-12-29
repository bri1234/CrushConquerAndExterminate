using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Strategy;

namespace GameAi.EconomyModel.TrainingApp.Composition;

/// <summary>Offline composition demonstrations using only the same observations and alternatives as the actor.</summary>
internal static class CompositionTeacher
{
    /// <summary>Labels a funded mix, preserving unfinished orders and explicitly replenishing observed losses.</summary>
    internal static int Select(StrategyObservation observation, IReadOnlyList<CompositionChoice> choices)
    {
        CompositionAction? support = observation.EnemyAircraft > 0 ? CompositionAction.AirDefense :
            observation.DamagedVehicles >= 2 ? CompositionAction.Repair :
            observation.EnemyVehicles >= 4 && observation.EnemyAirDefenses == 0 &&
                observation.Economy.Resources - observation.OutstandingCosts >= 25000 ? CompositionAction.AirSupport : null;
        var capability = choices.FirstOrDefault(choice => choice.Action == support);
        if (capability is not null) return Index(capability);
        var replenish = choices.FirstOrDefault(choice => choice.Action == CompositionAction.Replenish && choice.Features[59] > 0);
        if (replenish is not null) return Index(replenish);
        bool vehicles = observation.EnemyVehicles > 0 || observation.VisibleEnemyStrength + observation.RememberedEnemyStrength >= 6 || observation.NearbyThreatStrength >= 4;
        bool large = observation.Economy.Resources - observation.OutstandingCosts >= 18000;
        var wanted = vehicles ? large ? CompositionAction.VehiclesLarge : CompositionAction.VehiclesSmall
            : large ? CompositionAction.InfantryLarge : CompositionAction.InfantrySmall;
        var continuation = choices.FirstOrDefault(choice => choice.Action == CompositionAction.Continue);
        if (continuation is not null && (continuation.Vehicles > 0) == vehicles &&
            (continuation.Features[59] > 0 || continuation.Total == (vehicles ? large ? 20 : 10 : large ? 24 : 12)))
            return Index(continuation);
        var target = choices.FirstOrDefault(choice => choice.Action == wanted);
        target ??= choices.FirstOrDefault(choice => choice.Action == (vehicles ? CompositionAction.VehiclesSmall : CompositionAction.InfantrySmall));
        return target is null ? 0 : Index(target);

        /// <summary>Finds the actual offered candidate without inventing a new production request.</summary>
        int Index(CompositionChoice choice) => Enumerable.Range(0, choices.Count).First(index => ReferenceEquals(choice, choices[index]));
    }
}
