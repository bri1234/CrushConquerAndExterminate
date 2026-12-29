namespace GameAi.EconomyModel;

/// <summary>Fixed investment limits for the rule-based training baseline, not learned parameters.</summary>
public sealed record ReferenceEconomyPolicyOptions
{
    /// <summary>Gets the desired number of nonempty sources; zero disables automatic expansion.</summary>
    public int MaximumActiveSources { get; init; } = 1;

    /// <summary>Gets the desired fleet per active or deploying source; zero disables automatic oil investments.</summary>
    public int TankersPerSource { get; init; } = 2;

    /// <summary>Gets the automatic power-station upgrade ceiling; zero disables optional upgrades.</summary>
    public int EconomicUpgradeLevel { get; init; } = 1;
}
