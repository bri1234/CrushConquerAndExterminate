namespace GameCoreLib.Production;

/// <summary>Shared fixed-point production rules used by the game and economic projections.</summary>
public static class ProductionTiming
{
    /// <summary>Number of production scheduler steps per second.</summary>
    public const int StepsPerSecond = 30;
    /// <summary>Fixed-point units paid for one resource.</summary>
    public const int ResourceScale = 256;
    /// <summary>Minimum progress rate of a shared producer.</summary>
    public const int MinimumSharedRate = 20;

    /// <summary>Calculates the scheduler increment, including integer rounding.</summary>
    public static int BaseRate(int cost, int seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cost);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
        return checked(cost * ResourceScale / checked(seconds * StepsPerSecond)) + 1;
    }

    /// <summary>Applies producer sharing and construction speed to the base rate.</summary>
    public static int EffectiveRate(int baseRate, int productCount, bool construction, int buildingSpeed)
    {
        int rate = productCount > 1 ? Math.Max(MinimumSharedRate, baseRate / productCount) : baseRate;
        return construction ? checked(rate * buildingSpeed) : rate;
    }
}
