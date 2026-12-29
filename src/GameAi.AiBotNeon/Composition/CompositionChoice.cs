using GameAi.AiBotNeon.Strategy;

namespace GameAi.AiBotNeon.Composition;

/// <summary>Small supported production alternatives, including explicit waiting and replenishment.</summary>
public enum CompositionAction { Wait, Continue, InfantrySmall, InfantryLarge, VehiclesSmall, VehiclesLarge, Replenish, AirSupport, AirDefense, Repair, Motorized }

/// <summary>Absolute army totals and the complete production plan proposed by a candidate.</summary>
public sealed record CompositionChoice(CompositionAction Action, int Basic, int Secondary, int Vehicles,
    long MissingCost, StrategyPlan Plan, double[] Features)
{
    public int Aircraft { get; init; }
    public int AntiAir { get; init; }
    public bool RepairBay { get; init; }
    /// <summary>The concrete vehicle role retained when sightings change during a production commitment.</summary>
    public int? VehicleProduct { get; init; }
    public int Total => Basic + Secondary + Vehicles + Aircraft + AntiAir;

    /// <summary>Compares production totals independently of the action that selected them.</summary>
    public bool SameArmy(CompositionChoice other) => Basic == other.Basic && Secondary == other.Secondary && Vehicles == other.Vehicles &&
        Aircraft == other.Aircraft && AntiAir == other.AntiAir && RepairBay == other.RepairBay && VehicleProduct == other.VehicleProduct;
}
