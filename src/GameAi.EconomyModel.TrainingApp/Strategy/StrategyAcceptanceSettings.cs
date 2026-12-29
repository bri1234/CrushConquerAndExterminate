namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Fixed economic screening thresholds, supplied before fitting or final evaluation.</summary>
internal sealed record StrategyAcceptanceSettings
{
    public double MinimumMeanImprovement { get; init; } = 0.005;
    public double MaximumCaseRegression { get; init; } = 0.05;
    public double MaximumGroupRegression { get; init; } = 0.02;
    public int MaximumFirstIncomeDelayTicks { get; init; } = 1200;

    /// <summary>Rejects negative, nonfinite or unbounded tolerances before running games.</summary>
    internal void Validate()
    {
        double[] tolerances = [MinimumMeanImprovement, MaximumCaseRegression, MaximumGroupRegression];
        if (tolerances.Any(value => !double.IsFinite(value) || value is < 0 or > 1) || MaximumFirstIncomeDelayTicks < 0)
        {
            throw new ArgumentException("Invalid strategy acceptance thresholds.");
        }
    }
}
