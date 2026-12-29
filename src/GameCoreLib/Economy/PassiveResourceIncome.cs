namespace GameCoreLib.Economy;

/// <summary>Defines a recurring, indivisible resource payment in simulation ticks.</summary>
public sealed record PassiveResourceIncome(int Amount, int IntervalTicks)
{
    private static readonly PassiveResourceIncome HighYield = new(21, 6 * GameRules.TicksPerSecond);
    private static readonly PassiveResourceIncome LowYield = new(7, 6 * GameRules.TicksPerSecond);

    /// <summary>Gets the passive-income rule, or null for other building definitions.</summary>
    public static PassiveResourceIncome? ForBuilding(int definitionId) => definitionId switch
    {
        >= 90 and <= 92 => HighYield,
        >= 93 and <= 95 => LowYield,
        _ => null,
    };
}
