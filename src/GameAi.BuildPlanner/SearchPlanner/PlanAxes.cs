namespace GameAi.BuildPlanner;

/// <summary>
/// The three values a plan is rated on: resource income, early defense and early attack. The same
/// type holds measured values, their references and the normalized priorities.
/// </summary>
public readonly record struct PlanAxes(double Economy, double Defense, double Attack)
{
    /// <summary>Gets an axis by index: 0 economy, 1 defense, 2 attack.</summary>
    public double this[int axis] => axis switch
    {
        0 => Economy,
        1 => Defense,
        2 => Attack,
        _ => throw new ArgumentOutOfRangeException(nameof(axis)),
    };

    /// <summary>Number of axes.</summary>
    public const int Count = 3;

    /// <summary>Creates axes with one value set and the others zero.</summary>
    public static PlanAxes Single(int axis, double value) => axis switch
    {
        0 => new(value, 0, 0),
        1 => new(0, value, 0),
        2 => new(0, 0, value),
        _ => throw new ArgumentOutOfRangeException(nameof(axis)),
    };

    /// <inheritdoc/>
    public override string ToString() => $"E={Economy:F0} D={Defense:F0} A={Attack:F0}";
}
