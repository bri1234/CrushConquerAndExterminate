using System.Collections.Frozen;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>A complete desired outcome; spending and individual commands remain the economy's responsibility.</summary>
public sealed class StrategyPlan
{
    /// <summary>Gets the selected strategic alternative.</summary>
    public StrategyKind Kind { get; }

    /// <summary>Gets absolute unit, building and technology targets and investment ceilings.</summary>
    public EconomyDemand Demand { get; }

    /// <summary>Gets uncommitted funds protected for subsequent emergencies.</summary>
    public long ResourceReserve { get; }

    /// <summary>Gets visible source identities allowed for new extraction.</summary>
    public IReadOnlySet<Guid> AllowedExpansionSourceIds { get; }

    /// <summary>Gets whether this alternative can bypass the normal strategy hold time.</summary>
    public bool IsEmergency { get; }

    /// <summary>Gets a human-readable explanation for diagnostics and demonstration review.</summary>
    public string Reason { get; }

    /// <summary>Copies source permissions and rejects invalid strategic outputs.</summary>
    public StrategyPlan(StrategyKind kind, EconomyDemand demand, long resourceReserve,
        IEnumerable<Guid> allowedExpansionSourceIds, bool isEmergency, string reason)
    {
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentNullException.ThrowIfNull(allowedExpansionSourceIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentOutOfRangeException.ThrowIfNegative(resourceReserve);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        var sources = allowedExpansionSourceIds.ToFrozenSet();
        if (sources.Contains(Guid.Empty))
        {
            throw new ArgumentException("Expansion permissions require nonempty identities.", nameof(allowedExpansionSourceIds));
        }

        Kind = kind;
        Demand = demand;
        ResourceReserve = resourceReserve;
        AllowedExpansionSourceIds = sources;
        IsEmergency = isEmergency;
        Reason = reason;
    }
}
