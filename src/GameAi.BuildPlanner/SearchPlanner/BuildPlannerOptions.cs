using GameAi.BuildOrder;

namespace GameAi.BuildPlanner;

/// <summary>Tuning values of the build planner; the defaults follow the opening-book analysis.</summary>
public sealed record BuildPlannerOptions
{
    /// <summary>
    /// Tick after which towers and combat units no longer count as early. A completion at tick t counts
    /// with the factor (horizon − t) / horizon. 14400 ticks are 12 minutes.
    /// </summary>
    public int EarlyHorizonTicks { get; init; } = 14400;

    /// <summary>Weight of the sum of all normalized axes, which breaks ties of the weakest weighted axis.</summary>
    public double Epsilon { get; init; } = 0.05;

    /// <summary>Maximum number of passes over all parameters of one coordinate search.</summary>
    public int MaximumSweeps { get; init; } = 4;

    /// <summary>Maximum number of simulated candidates of one plan; the best candidate so far is returned when it is reached.</summary>
    public int MaximumEvaluations { get; init; } = 5000;

    /// <summary>Credit values a candidate can choose from.</summary>
    public IReadOnlyList<int> Credits { get; init; } = [0, 1000, 2000, 3000];

    /// <summary>
    /// Values of <see cref="BuildOrderStrategy.MaxOrdersPerProducer"/> a candidate can choose from. A limit
    /// above one lets later steps, such as units at a factory, start while the headquarters still builds.
    /// </summary>
    public IReadOnlyList<int> OrderLimits { get; init; } = [1, 2, 4];

    /// <summary>Tower roles a defense package can choose from.</summary>
    public IReadOnlyList<string> TowerRoles { get; init; } = [BuildOrderRoles.TowerLevel1, BuildOrderRoles.TowerLevel2];

    /// <summary>Largest number of towers of a defense package.</summary>
    public int MaximumTowers { get; init; } = 4;

    /// <summary>Unit roles an attack package can choose from.</summary>
    public IReadOnlyList<string> AttackUnitRoles { get; init; } = [BuildOrderRoles.InfantryType1, BuildOrderRoles.VehicleType2];

    /// <summary>Step of the unit value of an attack package, in resources.</summary>
    public int AttackValueStep { get; init; } = 500;

    /// <summary>Largest unit value of an attack package, in multiples of <see cref="AttackValueStep"/>.</summary>
    public int MaximumAttackValueLevel { get; init; } = 16;

    /// <summary>Largest number of factories that produce attack units.</summary>
    public int MaximumAttackFactories { get; init; } = 2;
}
