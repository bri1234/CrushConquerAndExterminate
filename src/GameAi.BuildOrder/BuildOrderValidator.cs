namespace GameAi.BuildOrder;

/// <summary>Findings about a build order for one catalog and initial state.</summary>
public sealed record BuildOrderValidation(IReadOnlyList<BuildOrderDiagnostic> Diagnostics)
{
    /// <summary>Whether the build order has no errors; findings that only change its form are allowed.</summary>
    public bool IsValid => !Diagnostics.Any(d => d.IsError);
}

/// <summary>
/// Checks a build order against the dependencies of a catalog and an initial state. The findings are
/// exactly the changes that <see cref="BuildOrderNormalizer"/> makes, so both always agree.
/// </summary>
public static class BuildOrderValidator
{
    /// <summary>Returns the findings ordered by step list, then sustain list, then position.</summary>
    public static BuildOrderValidation Validate(BuildOrderStrategy strategy, BuildOrderCatalog catalog, BuildOrderInitialState initial) =>
        new(BuildOrderNormalizer.Run(strategy, catalog, initial).Diagnostics.OrderBy(d => d.InSustain).ThenBy(d => d.Index).ToArray());
}
