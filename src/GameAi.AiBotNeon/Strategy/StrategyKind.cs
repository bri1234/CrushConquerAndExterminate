namespace GameAi.AiBotNeon.Strategy;

/// <summary>Bounded strategic alternatives, independent of faction-specific product identifiers.</summary>
public enum StrategyKind
{
    /// <summary>Establish income and initial production.</summary>
    Bootstrap,
    /// <summary>Increase sustainable economic capacity.</summary>
    Growth,
    /// <summary>Increase output from the existing economy.</summary>
    Production,
    /// <summary>Request a broader army composition.</summary>
    MixedArmy,
    /// <summary>Improve production and combat technology.</summary>
    Technology,
    /// <summary>Replace losses or urgently reinforce against observed pressure.</summary>
    Replacement,
    /// <summary>Restore previously established infrastructure and income.</summary>
    Recovery,
}
