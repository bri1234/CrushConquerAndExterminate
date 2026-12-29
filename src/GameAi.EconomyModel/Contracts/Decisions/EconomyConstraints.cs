using System.Collections.Frozen;

namespace GameAi.EconomyModel;

/// <summary>Hard admission constraints on new economic commitments.</summary>
public sealed class EconomyConstraints
{
    /// <summary>Gets resources protected from new commitments after outstanding costs are deducted.</summary>
    /// <remarks>This cannot protect against costs already committed. Urgent goals do not bypass it.</remarks>
    public long ResourceReserve { get; }

    /// <summary>Gets stable observed source IDs permitted for new deployment; an empty set forbids expansion.</summary>
    /// <remarks>Existing routes may still be maintained. The host checks route and placement feasibility.</remarks>
    public IReadOnlySet<int> AllowedExpansionSourceIds { get; }

    /// <summary>Copies source permissions and validates the reserve.</summary>
    public EconomyConstraints(long resourceReserve, IEnumerable<int> allowedExpansionSourceIds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(resourceReserve);
        ArgumentNullException.ThrowIfNull(allowedExpansionSourceIds);
        var sources = allowedExpansionSourceIds.ToFrozenSet();
        if (sources.Any(id => id <= 0))
        {
            throw new ArgumentException("Source identifiers must be positive.", nameof(allowedExpansionSourceIds));
        }

        ResourceReserve = resourceReserve;
        AllowedExpansionSourceIds = sources;
    }
}
