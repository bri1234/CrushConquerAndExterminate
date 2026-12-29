namespace GameAi.EconomyModel;

/// <summary>Past-only economic throughput and observable pressure, with zero defaults for snapshot-only hosts.</summary>
public sealed record EconomyOperatingMetrics(double IncomePerSecond = 0, double SpendingPerSecond = 0,
    double CompletedUnitsPerSecond = 0, double BlockedTankerFraction = 0,
    double LoadedTankerFraction = 0, int VisibleThreats = 0);
