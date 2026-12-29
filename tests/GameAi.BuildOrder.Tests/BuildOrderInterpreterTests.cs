using GameAi.BuildOrder;
using System.Text.Json;
using Xunit;
using static GameAi.BuildOrder.Tests.TestCatalog;

namespace GameAi.BuildOrder.Tests;

/// <summary>Checks the issuing rules of the interpreter on hand-built observations.</summary>
public sealed class BuildOrderInterpreterTests
{
    private static readonly BuildOrderBuilding Hq = new(1, Headquarters, 0), Factory = new(2, VehicleFactory, 0);

    /// <summary>A step without producer blocks all later steps, even those that could start.</summary>
    [Fact]
    public void LaterStepsDoNotOvertake() =>
        Assert.Empty(Decide(Read(["Tanker", "InfantryFactory"]), Observe(buildings: [Hq])));

    /// <summary>The headquarters builds at most two buildings, while the vehicle factory produces a tanker in parallel.</summary>
    [Fact]
    public void LimitAppliesPerProducer()
    {
        var actions = Decide(Read(["PowerStation", "InfantryFactory", "Tanker", "ResearchBuilding"], limit: 2), Observe(buildings: [Hq, Factory]));
        Assert.Equal([Produce(PowerStation, 1), Produce(InfantryFactory, 1), Produce(Tanker, 2)], actions);
    }

    /// <summary>An absolute count issues all eligible copies in one decision, as repeated steps do.</summary>
    [Fact]
    public void AbsoluteCountKeepsParallelOrders()
    {
        var strategy = new BuildOrderStrategy([new(BuildStepKind.Building, PowerStation, 2)], [], 0, 2);
        Assert.Equal([Produce(PowerStation, 1), Produce(PowerStation, 1)],
            Decide(strategy, Observe(buildings: [Hq])));
        var units = new BuildOrderStrategy([new(BuildStepKind.Unit, Infantry, 4)], [], 0, 1);
        Assert.Equal(4, Decide(units, Observe(buildings: [Hq, new(2, InfantryFactory, 0)])).Count);
    }

    /// <summary>An absolute extractor target deploys an available vehicle while another copy is unaffordable.</summary>
    [Fact]
    public void AbsoluteExtractorCountDeploysPartialProgress()
    {
        var strategy = new BuildOrderStrategy([new(BuildStepKind.Extractor, Extractor, 2)], [], 0, 1);
        BuildOrderSource[] sources = [new(1, 1000, 100, false, false), new(2, 1000, 120, false, false)];
        Assert.Equal([new BuildOrderAction(BuildOrderActionKind.Deploy, ExtractorVehicle, SourceId: 1)],
            Decide(strategy, Observe(resources: 0, buildings: [Hq, Factory],
                units: new()
                {
                    [ExtractorVehicle] = 1
                }, sources: sources)));
    }

    /// <summary>Running orders plus the new cost may exceed the resources by at most the credit.</summary>
    [Fact]
    public void FundingRuleUsesOutstandingCosts()
    {
        var strategy = Read(["PowerStation"]);
        Assert.Empty(Decide(strategy, Observe(resources: 250, buildings: [Hq])));
        Assert.Single(Decide(Read(["PowerStation"], credit: 50), Observe(resources: 250, buildings: [Hq])));
        Assert.Empty(Decide(Read(["PowerStation"], limit: 2), Observe(resources: 350, buildings: [Hq], orders: [new(1, Tower, 1, 100)])));
    }

    /// <summary>A step after Wait starts only when the steps before it are completed, not merely under construction.</summary>
    [Fact]
    public void WaitNeedsCompletion()
    {
        var strategy = Read(["InfantryFactory", "Wait", "PowerStation"], limit: 2);
        Assert.Empty(Decide(strategy, Observe(buildings: [Hq], orders: [new(1, InfantryFactory, 1, 50)])));
        Assert.Equal([Produce(PowerStation, 1)], Decide(strategy, Observe(buildings: [Hq, new(3, InfantryFactory, 0)])));
    }

    /// <summary>Parameter tokens change credit and limit for the following steps only.</summary>
    [Fact]
    public void ParameterTokensApplyToFollowingSteps()
    {
        Assert.Empty(Decide(Read(["Credit:-100", "InfantryFactory"]), Observe(resources: 150, buildings: [Hq])));
        Assert.Single(Decide(Read(["Credit:-100", "InfantryFactory"]), Observe(resources: 250, buildings: [Hq])));
        Assert.Single(Decide(Read(["PowerStation", "InfantryFactory"]), Observe(buildings: [Hq])));
        Assert.Equal(2, Decide(Read(["PowerStation", "Limit:2", "InfantryFactory"]), Observe(buildings: [Hq])).Count);
    }

    /// <summary>Upgrades use the first research building, target the highest level and wait for a running upgrade.</summary>
    [Fact]
    public void UpgradesRunOneAtATime()
    {
        var strategy = Read(["Upgrade:VehicleFactory"]);
        BuildOrderBuilding[] buildings = [Hq, Factory, new(3, VehicleFactory, 1), new(4, Research, 0)];
        Assert.Empty(Decide(Read(["Upgrade:VehicleFactory*2"]), Observe(buildings: buildings, orders: [new(4, Research, 1, 100, UpgradeTargetId: 4)])));
        Assert.Equal([new BuildOrderAction(BuildOrderActionKind.Upgrade, ProducerId: 4, TargetId: 3)],
            Decide(Read(["Upgrade:VehicleFactory*2"]), Observe(buildings: buildings)));
        Assert.Empty(Decide(strategy, Observe(buildings: buildings)));
    }

    /// <summary>
    /// Upgrades raise the highest station below the level first; a step for two stations then upgrades the
    /// other one, and a station built later does not reopen the finished steps.
    /// </summary>
    [Fact]
    public void UpgradesReachLevelOnSeveralBuildings()
    {
        var strategy = new BuildOrderStrategy([new(BuildStepKind.Upgrade, PowerStation, 2), new(BuildStepKind.Upgrade, PowerStation, 1, Buildings: 2)],
            [], 0, 1);
        var interpreter = new BuildOrderInterpreter(strategy, Create());
        BuildOrderBuilding[] buildings = [Hq, new(2, PowerStation, 0), new(3, PowerStation, 0), new(4, Research, 0)];
        Assert.Equal([new BuildOrderAction(BuildOrderActionKind.Upgrade, ProducerId: 4, TargetId: 2)], interpreter.Decide(Observe(buildings: buildings)));
        buildings[1] = buildings[1] with
        {
            Level = 1
        };
        Assert.Equal([new BuildOrderAction(BuildOrderActionKind.Upgrade, ProducerId: 4, TargetId: 2)],
            interpreter.Decide(Observe(tick: 1, buildings: buildings)));
        buildings[1] = buildings[1] with
        {
            Level = 2
        };
        Assert.Equal([new BuildOrderAction(BuildOrderActionKind.Upgrade, ProducerId: 4, TargetId: 3)],
            interpreter.Decide(Observe(tick: 2, buildings: buildings)));
        buildings[2] = buildings[2] with
        {
            Level = 1
        };
        Assert.Empty(interpreter.Decide(Observe(tick: 3, buildings: [.. buildings, new(5, PowerStation, 0)])));
        Assert.Equal([2, 3], interpreter.Progress.Select(progress => progress.CompletionTick));
    }

    /// <summary>An extractor step produces the vehicle, deploys it on the shortest trip, and is skipped without a free source.</summary>
    [Fact]
    public void ExtractorIsProducedDeployedOrSkipped()
    {
        var strategy = Read(["OilExtractor", "InfantryFactory"]);
        BuildOrderSource[] sources = [new(1, 1000, 300, false, false), new(2, 1000, 100, false, false)];
        Assert.Equal([Produce(ExtractorVehicle, 2), Produce(InfantryFactory, 1)], Decide(strategy, Observe(buildings: [Hq, Factory], sources: sources)));
        Assert.Contains(new BuildOrderAction(BuildOrderActionKind.Deploy, ExtractorVehicle, SourceId: 2),
            Decide(strategy, Observe(buildings: [Hq, Factory], units: new()
            {
                [ExtractorVehicle] = 1
            }, sources: sources)));
        var interpreter = new BuildOrderInterpreter(strategy, Create());
        Assert.Equal([Produce(InfantryFactory, 1)], interpreter.Decide(Observe(buildings: [Hq, Factory], sources: [new(1, 0, 100, false, false)])));
        Assert.Equal("No free oil source.", interpreter.Progress[0].SkipReason);
    }

    /// <summary>A unit goes to the eligible producer with the fewest queued copies; extending a queue needs no free slot.</summary>
    [Fact]
    public void UnitsGoToLeastBusyProducer()
    {
        BuildOrderBuilding[] barracks = [Hq, new(2, InfantryFactory, 0), new(3, InfantryFactory, 0)];
        var actions = Decide(Read(["30*5"]), Observe(buildings: barracks, orders: [new(2, Infantry, 3, 10)]));
        Assert.Equal([Produce(Infantry, 3), Produce(Infantry, 3)], actions);
    }

    /// <summary>Sustained units are ordered once all steps are started, one order per eligible producer.</summary>
    [Fact]
    public void SustainStartsAfterAllSteps()
    {
        BuildOrderBuilding[] barracks = [Hq, new(2, InfantryFactory, 0), new(3, InfantryFactory, 0)];
        Assert.Equal([Produce(Infantry, 2), Produce(Infantry, 3)], Decide(Read(["InfantryFactory"], ["30"]), Observe(buildings: barracks)));
        Assert.Empty(Decide(Read(["Tanker"], ["30"]), Observe(buildings: barracks)));
    }

    /// <summary>Progress keeps the first decision tick of start and completion.</summary>
    [Fact]
    public void ProgressRecordsFirstTicks()
    {
        var interpreter = new BuildOrderInterpreter(Read(["InfantryFactory"]), Create());
        interpreter.Decide(Observe(tick: 10, buildings: [Hq]));
        interpreter.Decide(Observe(tick: 20, buildings: [Hq], orders: [new(1, InfantryFactory, 1, 50)]));
        interpreter.Decide(Observe(tick: 50, buildings: [Hq, new(2, InfantryFactory, 0)]));
        var progress = Assert.Single(interpreter.Progress);
        Assert.Equal(10, progress.StartTick);
        Assert.Equal(50, progress.CompletionTick);
    }

    /// <summary>Runs one decision of a fresh interpreter.</summary>
    private static IReadOnlyList<BuildOrderAction> Decide(BuildOrderStrategy strategy, BuildOrderObservation observation) =>
        new BuildOrderInterpreter(strategy, Create()).Decide(observation);

    /// <summary>
    /// Buildings and units that the catalog does not know are counted without harm, also in later
    /// decisions of the same interpreter, and do not disturb the steps.
    /// </summary>
    [Fact]
    public void UnknownDefinitionsInTheObservationAreTolerated()
    {
        const int Unknown = 9999;
        var interpreter = new BuildOrderInterpreter(Read(["PowerStation"]), Create());
        var observation = Observe(buildings: [Hq, new(5, Unknown, 0)], units: new() { [Unknown] = 3 });
        Assert.Equal([Produce(PowerStation, 1)], interpreter.Decide(observation));
        Assert.Equal([Produce(PowerStation, 1)], interpreter.Decide(observation));
    }

    /// <summary>Creates a produce command.</summary>
    private static BuildOrderAction Produce(int product, int producer) => new(BuildOrderActionKind.Produce, product, producer);

    /// <summary>Creates an observation with generous resources unless stated otherwise.</summary>
    private static BuildOrderObservation Observe(int tick = 0, long resources = 10000, BuildOrderBuilding[]? buildings = null,
        Dictionary<int, int>? units = null, BuildOrderProductionOrder[]? orders = null, BuildOrderSource[]? sources = null) =>
        new(tick, resources, buildings ?? [], units ?? [], orders ?? [], sources ?? [new(1, 1000, 100, false, false)]);
}
