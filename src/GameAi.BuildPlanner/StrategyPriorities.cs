namespace GameAi.BuildPlanner;

/// <summary>
/// Relative priorities of early defense, early attack and resource income, each from 0 to 1.
/// Only the ratio matters: (1, 1, 1) and (0.5, 0.5, 0.5) describe the same balanced strategy.
/// </summary>
public sealed record StrategyPriorities
{
    /// <summary>Creates priorities and checks that each lies between 0 and 1.</summary>
    public StrategyPriorities(double defense, double attack, double economy)
    {
        foreach (double value in new[] { defense, attack, economy })
        {
            if (!(value is >= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(defense), "Priorities must lie between 0 and 1.");
            }
        }

        Defense = defense;
        Attack = attack;
        Economy = economy;
    }

    /// <summary>Priority of towers that are finished early.</summary>
    public double Defense
    {
        get;
    }

    /// <summary>Priority of combat units that are finished early.</summary>
    public double Attack
    {
        get;
    }

    /// <summary>Priority of the resource income over the planning horizon.</summary>
    public double Economy
    {
        get;
    }

    /// <summary>Pure economy, used when every priority is zero.</summary>
    public static StrategyPriorities EconomyOnly { get; } = new(0, 0, 1);

    /// <summary>
    /// Scales the priorities so that the largest becomes 1. All zero means pure economy, because a
    /// camp without any priority still needs income.
    /// </summary>
    public PlanAxes Normalized()
    {
        double maximum = Math.Max(Economy, Math.Max(Defense, Attack));
        return maximum == 0 ? new(1, 0, 0) : new(Economy / maximum, Defense / maximum, Attack / maximum);
    }
}
