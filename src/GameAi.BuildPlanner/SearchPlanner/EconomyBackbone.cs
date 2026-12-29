using GameAi.BuildOrder;

namespace GameAi.BuildPlanner;

/// <summary>
/// One entry of a plan before targets are assigned: a role and, for upgrades, the level and number
/// of buildings, for other steps the number of additional copies or an absolute minimum count.
/// </summary>
/// <param name="Kind">Building, unit, extractor or upgrade.</param>
/// <param name="Role">Role name of the product or of the upgraded building.</param>
/// <param name="ToLevel">Target level of an upgrade.</param>
/// <param name="Buildings">Number of buildings an upgrade brings to its level.</param>
/// <param name="Copies">Number of copies a building, unit or extractor step adds.</param>
/// <param name="AtLeast">When positive, the step only raises the count to this number instead of adding copies.</param>
internal sealed record PlanItem(BuildStepKind Kind, string Role, int ToLevel = 0, int Buildings = 1, int Copies = 1, int AtLeast = 0);

/// <summary>
/// The economic build-up in the order of return per resource, as found by the opening-book analysis:
/// power stations until the first extractor has two tankers, a second extractor with two more power
/// stations, then the passive-income buildings behind the headquarters upgrades, and finally the
/// power-station upgrades. The variants cover the shortage of money (low-yield buildings first) and
/// its abundance (research in parallel to construction, a third extractor with tankers).
/// </summary>
internal static class EconomyBackbone
{
    /// <summary>
    /// First backbone position at which a package may be inserted: after the first power station.
    /// Without it, a package spends the starting money and the camp never earns anything.
    /// </summary>
    public const int FirstPackagePosition = 1;

    /// <summary>Number of power stations and passive-income buildings of each kind, the building limit.</summary>
    private const int BuildingLimit = 4;

    /// <summary>Highest upgrade level.</summary>
    private const int MaximumLevel = 5;

    /// <summary>Headquarters level that the low-yield buildings require.</summary>
    private const int LowYieldLevel = 3;

    /// <summary>Vehicle factory level that tankers require.</summary>
    private const int TankerFactoryLevel = 2;

    /// <summary>Creates the backbone of a candidate.</summary>
    public static IReadOnlyList<PlanItem> Create(PlanCandidate candidate)
    {
        var items = new List<PlanItem>
        {
            Build(BuildOrderRoles.PowerStation),
            Build(BuildOrderRoles.PowerStation),
            Build(BuildOrderRoles.VehicleFactory),
            new(BuildStepKind.Extractor, BuildOrderRoles.OilExtractor),
        };
        if (candidate.EarlyResearch)
        {
            items.AddRange([Build(BuildOrderRoles.ResearchBuilding), Build(BuildOrderRoles.PowerStation),
                Upgrade(BuildOrderRoles.Headquarters, LowYieldLevel), Build(BuildOrderRoles.PowerStation)]);
        }
        else
        {
            items.AddRange([Build(BuildOrderRoles.PowerStation), Build(BuildOrderRoles.PowerStation),
                Build(BuildOrderRoles.ResearchBuilding), Upgrade(BuildOrderRoles.Headquarters, LowYieldLevel)]);
        }

        PlanItem[] extractor =
        [
            new(BuildStepKind.Extractor, BuildOrderRoles.OilExtractor), Upgrade(BuildOrderRoles.VehicleFactory, TankerFactoryLevel),
            new(BuildStepKind.Unit, BuildOrderRoles.Tanker), new(BuildStepKind.Unit, BuildOrderRoles.Tanker),
        ];
        if (candidate.ThirdExtractor == ThirdExtractorTiming.Early)
        {
            items.AddRange(extractor);
        }

        var high = Enumerable.Repeat(Build(BuildOrderRoles.HighYieldBuilding), BuildingLimit)
            .Prepend(Upgrade(BuildOrderRoles.Headquarters, MaximumLevel)).ToArray();
        var low = Enumerable.Repeat(Build(BuildOrderRoles.LowYieldBuilding), BuildingLimit).ToArray();
        PlanItem[] late = candidate.ThirdExtractor == ThirdExtractorTiming.Late ? extractor : [];
        items.AddRange(candidate.LowYieldFirst ? [.. low, .. late, .. high] : [.. high, .. late, .. low]);
        items.Add(new(BuildStepKind.Upgrade, BuildOrderRoles.PowerStation, MaximumLevel, BuildingLimit));
        return items;
    }

    /// <summary>Creates a building step.</summary>
    private static PlanItem Build(string role) => new(BuildStepKind.Building, role);

    /// <summary>Creates an upgrade of one building to a level.</summary>
    private static PlanItem Upgrade(string role, int level) => new(BuildStepKind.Upgrade, role, level);
}
