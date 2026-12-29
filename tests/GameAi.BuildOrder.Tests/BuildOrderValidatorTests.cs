using GameAi.BuildOrder;
using Xunit;
using static GameAi.BuildOrder.BuildOrderDiagnosticKind;
using static GameAi.BuildOrder.Tests.TestCatalog;

namespace GameAi.BuildOrder.Tests;

/// <summary>Checks that the validator reports every change of the normalizer at the input entry that caused it.</summary>
public sealed class BuildOrderValidatorTests
{
    /// <summary>A build order in canonical form has no findings.</summary>
    [Fact]
    public void AcceptsCanonicalOrder()
    {
        var validation = Validate(["VehicleFactory", "Wait", "OilExtractor", "Tanker", "Limit:2"], ["20"]);
        Assert.Empty(validation.Diagnostics);
        Assert.True(validation.IsValid);
    }

    /// <summary>Every inserted prerequisite is an error at the step that needs it.</summary>
    [Fact]
    public void ReportsMissingPrerequisites()
    {
        var validation = Validate(["PowerStation", "31"]);
        Assert.False(validation.IsValid);
        Assert.Equal([(MissingPrerequisite, 1, VehicleFactory), (MissingPrerequisite, 1, Research), (MissingPrerequisite, 1, VehicleFactory)],
            Findings(validation));
    }

    /// <summary>A prerequisite listed after its dependent step is reported as missing there and as redundant at its own position.</summary>
    [Fact]
    public void ReportsPrerequisiteInWrongOrder() =>
        Assert.Equal([(MissingPrerequisite, 0, InfantryFactory), (Redundant, 1, InfantryFactory)], Findings(Validate(["30", "InfantryFactory"])));

    /// <summary>Counts above the building limit, levels above the technology limit and upgrades of fixed buildings are errors.</summary>
    [Fact]
    public void ReportsUnreachableSteps()
    {
        var validation = Validate(["Headquarters*2", "40*3", "Upgrade:VehicleFactory*4", "Upgrade:InfantryFactory"]);
        Assert.Equal([(Unreachable, 1, Headquarters), (Unreachable, 4, Tower), (MissingPrerequisite, 5, VehicleFactory),
            (MissingPrerequisite, 5, Research), (Unreachable, 8, VehicleFactory), (Unreachable, 9, InfantryFactory)], Findings(validation));
        Assert.Equal([(Unreachable, 0, HeavyVehicle)], Findings(Validate(["31", "PowerStation"], catalog: Create(technologyLimit: 1))));
    }

    /// <summary>Wait and parameter entries without effect are findings that keep the build order valid.</summary>
    [Fact]
    public void IneffectiveEntriesKeepOrderValid()
    {
        var validation = Validate(["Wait", "Credit:0", "PowerStation", "Wait", "Wait", "Limit:3", "Limit:2", "InfantryFactory", "Credit:10", "Wait"]);
        Assert.True(validation.IsValid);
        Assert.Equal([(Ineffective, 0, 0), (Ineffective, 1, 0), (Ineffective, 4, 0), (Ineffective, 5, 0), (Ineffective, 8, 0), (Ineffective, 9, 0)],
            Findings(validation));
    }

    /// <summary>Findings about sustained units carry the position in the sustain list.</summary>
    [Fact]
    public void ReportsSustainEntries()
    {
        var validation = Validate(["PowerStation", "InfantryFactory"], ["30", "31", "30"], catalog: Create(technologyLimit: 1));
        var finding = Assert.Single(validation.Diagnostics, d => d.Kind == Unreachable);
        Assert.Equal((1, true, HeavyVehicle), (finding.Index, finding.InSustain, finding.DefinitionId));
        Assert.Contains(validation.Diagnostics, d => d is { Kind: Redundant, Index: 2, InSustain: true, DefinitionId: Infantry });
        Assert.Equal([(MissingPrerequisite, 0, true)],
            BuildOrderValidator.Validate(Read(["PowerStation"], ["30"]), Create(), Start).Diagnostics.Select(d => (d.Kind, d.Index, d.InSustain)));
    }

    /// <summary>The normalized form of any build order validates without findings.</summary>
    [Theory]
    [InlineData("31", "PowerStation", "Wait", "Wait", "Credit:5")]
    [InlineData("30", "InfantryFactory", "Headquarters*2", "Upgrade:InfantryFactory")]
    [InlineData("OilExtractor*3", "PowerStation", "Tanker*2", "32")]
    public void NormalizedOrderHasNoFindings(params string[] steps)
    {
        var normalized = BuildOrderNormalizer.Normalize(Read(steps, ["31"]), Create(), Start);
        Assert.Empty(BuildOrderValidator.Validate(normalized, Create(), Start).Diagnostics);
    }

    /// <summary>Validates tokens against the catalog and the start with only a headquarters.</summary>
    private static BuildOrderValidation Validate(string[] steps, string[]? sustain = null, BuildOrderCatalog? catalog = null) =>
        BuildOrderValidator.Validate(Read(steps, sustain, catalog: catalog), catalog ?? Create(), Start);

    /// <summary>Reduces findings to kind, position and definition.</summary>
    private static IEnumerable<(BuildOrderDiagnosticKind, int, int)> Findings(BuildOrderValidation validation) =>
        validation.Diagnostics.Select(d => (d.Kind, d.Index, d.DefinitionId));
}
