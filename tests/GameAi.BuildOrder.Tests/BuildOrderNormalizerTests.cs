using GameAi.BuildOrder;
using Xunit;
using static GameAi.BuildOrder.Tests.TestCatalog;

namespace GameAi.BuildOrder.Tests;

/// <summary>Checks prerequisite insertion, removal of impossible steps and the canonical form.</summary>
public sealed class BuildOrderNormalizerTests
{
    /// <summary>An absolute station count grants one tanker per station when prerequisites are normalized.</summary>
    [Fact]
    public void AbsoluteStationCountGrantsAllTankers()
    {
        var strategy = new BuildOrderStrategy([new(BuildStepKind.Building, PowerStation, 2),
            new(BuildStepKind.Unit, Tanker, 2)], [], 0, 1);
        var normalized = BuildOrderNormalizer.Normalize(strategy, Create(), Start);
        Assert.Equal(strategy.Steps, normalized.Steps);
    }

    /// <summary>A unit that needs a producer level gets the factory, the research building and one upgrade to that level.</summary>
    [Fact]
    public void InsertsProducerAndTechnology()
    {
        Assert.Equal(["VehicleFactory", "ResearchBuilding", "Upgrade:VehicleFactory", "31"], Normalize(["31"]));
        Assert.Equal(new BuildStep(BuildStepKind.Upgrade, VehicleFactory, 2), BuildOrderNormalizer.Normalize(Read(["31"]), Create(), Start).Steps[2]);
    }

    /// <summary>An upgrade of several buildings gets their total count and the research building inserted before it.</summary>
    [Fact]
    public void UpgradeInsertsItsBuildings()
    {
        var normalized = BuildOrderNormalizer.Normalize(new([new(BuildStepKind.Upgrade, PowerStation, 1, Buildings: 2)], [], 0, 1), Create(), Start);
        Assert.Equal([new(BuildStepKind.Building, PowerStation, 2), new(BuildStepKind.Building, Research),
            new(BuildStepKind.Upgrade, PowerStation, 1, Buildings: 2)], normalized.Steps);
    }

    /// <summary>
    /// Upgrades leave with explicit levels; one without level targets the next level after those listed before it,
    /// and one that enough buildings already reach, or that needs more buildings than allowed, is removed.
    /// </summary>
    [Fact]
    public void UpgradesGetExplicitLevels()
    {
        var strategy = new BuildOrderStrategy(
        [
            new(BuildStepKind.Upgrade, PowerStation, 2, Buildings: 2), new(BuildStepKind.Upgrade, PowerStation, 1),
            new(BuildStepKind.Upgrade, PowerStation), new(BuildStepKind.Upgrade, PowerStation, 1, Buildings: 6),
        ], [], 0, 1);
        var normalized = BuildOrderNormalizer.Normalize(strategy, Create(), Start);
        Assert.Equal([new(BuildStepKind.Building, PowerStation, 2), new(BuildStepKind.Building, Research),
            new(BuildStepKind.Upgrade, PowerStation, 2, Buildings: 2), new(BuildStepKind.Upgrade, PowerStation, 3)], normalized.Steps);
        Assert.Equal(normalized.Steps, BuildOrderNormalizer.Normalize(normalized, Create(), Start).Steps);
    }

    /// <summary>A unit that needs a weapons level gets the weapons building and its upgrade.</summary>
    [Fact]
    public void InsertsWeaponsPrerequisite() =>
        Assert.Equal(["InfantryFactory", "WeaponsBuilding", "ResearchBuilding", "Upgrade:WeaponsBuilding", "32"], Normalize(["32"]));

    /// <summary>An inserted prerequisite covers a later listed step instead of doubling it, and normalizing twice changes nothing.</summary>
    [Fact]
    public void InsertedPrerequisiteCoversListedStep()
    {
        Assert.Equal(["InfantryFactory", "30"], Normalize(["30", "InfantryFactory"]));
        string[] twice = Normalize(["30", "InfantryFactory", "InfantryFactory"]);
        Assert.Equal(["InfantryFactory", "30", "InfantryFactory"], twice);
        Assert.Equal(twice, Normalize(twice));
    }

    /// <summary>The free tanker of a power station needs no vehicle factory; a second tanker does.</summary>
    [Fact]
    public void GrantedTankerNeedsNoFactory()
    {
        Assert.Equal(["PowerStation", "Tanker"], Normalize(["PowerStation", "Tanker"]));
        Assert.Equal(["PowerStation", "Tanker", "VehicleFactory", "Tanker"], Normalize(["PowerStation", "Tanker*2"]));
    }

    /// <summary>An extractor needs the producer of its deployment vehicle.</summary>
    [Fact]
    public void ExtractorNeedsVehicleProducer() => Assert.Equal(["VehicleFactory", "OilExtractor"], Normalize(["OilExtractor"]));

    /// <summary>Counts above the building limit, levels above the technology limit and upgrades of fixed buildings are removed.</summary>
    [Fact]
    public void RemovesImpossibleSteps()
    {
        Assert.Equal(["Headquarters", "40*2", "VehicleFactory", "ResearchBuilding", "Upgrade:VehicleFactory*3"],
            Normalize(["Headquarters*2", "40*3", "Upgrade:VehicleFactory*4", "Upgrade:InfantryFactory"]));
        Assert.Equal(["PowerStation"], Normalize(["31", "PowerStation"], catalog: Create(technologyLimit: 1)));
    }

    /// <summary>Wait tokens at the ends and repeated ones, and redundant parameter tokens are removed.</summary>
    [Fact]
    public void RemovesEntriesWithoutEffect()
    {
        string[] steps = ["Wait", "Credit:0", "PowerStation", "Wait", "Wait", "Limit:3", "Limit:2", "InfantryFactory", "Credit:10", "Wait"];
        Assert.Equal(["PowerStation", "Wait", "Limit:2", "InfantryFactory"], Normalize(steps));
        var withSustain = BuildOrderNormalizer.Normalize(Read(steps, ["30"]), Create(), Start);
        Assert.Equal(["PowerStation", "Wait", "Limit:2", "InfantryFactory", "Credit:10"], Steps(withSustain));
    }

    /// <summary>Prerequisites of sustained units are appended to the list, and duplicates are removed.</summary>
    [Fact]
    public void SustainAppendsPrerequisites()
    {
        var strategy = BuildOrderNormalizer.Normalize(Read(["PowerStation"], ["31", "31"]), Create(), Start);
        Assert.Equal(["PowerStation", "VehicleFactory", "ResearchBuilding", "Upgrade:VehicleFactory"], Steps(strategy));
        Assert.Equal([HeavyVehicle], strategy.Sustain);
    }

    /// <summary>Prerequisites present at the start are not inserted.</summary>
    [Fact]
    public void InitialStateAvoidsInsertion()
    {
        var initial = new BuildOrderInitialState([new(1, Headquarters, 0), new(2, VehicleFactory, 2), new(3, Research, 0)], new Dictionary<int, int>());
        Assert.Equal(["31"], Normalize(["31"], initial));
    }
}
