namespace GameAi.EconomyModel;

/// <summary>Strategic investment ceilings and expected sustainable expenditure, retained between production requests.</summary>
/// <remarks>Ceilings offer alternatives; they do not require buying every permitted asset.</remarks>
public sealed record EconomyCapacityTargets(int MaximumActiveSources = 0, int TankersPerSource = 0,
    int EconomicUpgradeLevel = 0, int MaximumProducersPerType = 1, double DesiredIncomePerSecond = 0)
{
    /// <summary>Gets whether strategy permits continued investment even when temporary unit goals are complete.</summary>
    public bool AllowsInvestment => MaximumActiveSources > 0 && TankersPerSource > 0;

    /// <summary>Rejects unbounded or nonfinite strategic requests before candidate generation.</summary>
    public void Validate()
    {
        if (MaximumActiveSources is < 0 or > 4 || TankersPerSource is < 0 or > 4 ||
            EconomicUpgradeLevel is < 0 or > 5 || MaximumProducersPerType is < 1 or > 4 ||
            !double.IsFinite(DesiredIncomePerSecond) || DesiredIncomePerSecond is < 0 or > 1000000)
        {
            throw new ArgumentException("Invalid economic capacity targets.");
        }
    }
}
