using System.Text.Json;
using GameAi.EconomyModel;
using Xunit;
using static GameAi.EconomyModel.Tests.SearchFixture;

namespace GameAi.EconomyModel.Tests;

/// <summary>Exercises the reference controller through complete episodes and delayed execution contexts.</summary>
public sealed class ReferenceEconomyPolicyTests
{
    /// <summary>Builds income from a headquarters and completes demand without rejected commands or surplus units.</summary>
    [Fact]
    public void BuildsEconomyAndServesDemand()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(), Unit, 30)]);
        var scenario = Scenario() with { InitialResources = 160, Buildings = [new(Headquarters)] };
        var step = Run(environment, scenario, demand, new(10, [1]), new());

        Assert.Equal(1, step.Fulfillment);
        Assert.Equal(30, step.Result!.Units[Unit].Available);
        Assert.Equal(2, step.Result.Units[Tanker].Available);
        Assert.Single(step.Result.Buildings, building => building.DefinitionId == Station);
        Assert.Single(step.Result.Buildings, building => building.DefinitionId == Factory);
        Assert.Single(step.Result.Commands, command => command.Action.Kind == EconomyActionKind.Deploy);
        Assert.True(step.Result.TankerIncome > 200);
        Assert.True(step.Result.Resources >= 10);

        var waiting = new EconomyTrainingEnvironment(Definitions());
        var idle = Run(waiting, scenario, demand, new(10, [1]), null);
        Assert.True(step.Fulfillment > idle.Fulfillment);
        Assert.True(step.Result.TankerIncome > idle.Result!.TankerIncome);
    }

    /// <summary>Missing research, weapons technology and producer levels are prepared without duplicate infrastructure.</summary>
    [Fact]
    public void ResolvesTechnologyPrerequisites()
    {
        var original = Definitions();
        var definitions = Catalog(original.Products.Values.Select(product => product.Id == Heavy
            ? product with { RequiredWeaponsDefinitionId = Station, RequiredWeaponsLevel = 1 }
            : product.Id == Station ? product with { Upgradeable = true, FactionWideLevel = true } : product));
        var environment = new EconomyTrainingEnvironment(definitions);
        var step = Run(environment, Scenario() with { Buildings = [new(Headquarters)] },
            new([new EconomyUnitGoal(Guid.NewGuid(), Heavy, 3)]), new(0, []), DemandOnly());

        Assert.Equal(1, step.Fulfillment);
        Assert.Equal(3, step.Result!.Units[Heavy].Available);
        Assert.Equal(2, step.Result.Buildings.Single(building => building.DefinitionId == Factory).Level);
        Assert.Equal(1, step.Result.Buildings.Single(building => building.DefinitionId == Station).Level);
        Assert.Single(step.Result.Buildings, building => building.DefinitionId == Research);
    }

    /// <summary>Urgency and then earlier deadlines decide who receives a scarce production budget.</summary>
    [Fact]
    public void UrgencyAndDeadlinesOrderAffordableGoals()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        var normal = new EconomyUnitGoal(Guid.NewGuid(), Unit, 2, DeadlineTick: 1);
        var later = new EconomyUnitGoal(Guid.NewGuid(), Tanker, 2, EconomyGoalPriority.Urgent, 20);
        var earlier = new EconomyUnitGoal(Guid.NewGuid(), ExtractorVehicle, 2, EconomyGoalPriority.Urgent, 10);
        environment.Reset(Scenario() with { InitialResources = 25 }, new([normal, later, earlier]), new(5, [1]));
        var decision = new ReferenceEconomyPolicy().Decide(environment.Current);
        Assert.Equal(earlier.Id, Assert.Single(decision.Actions).GoalId);
        Assert.Equal(ExtractorVehicle, decision.Actions[0].Action.ProductId);
        environment.Step(decision);
        Assert.Empty(new ReferenceEconomyPolicy().Decide(environment.Current).Actions);
    }

    /// <summary>Coverage includes granted tankers and pending production; reserve and command limits are hard constraints.</summary>
    [Fact]
    public void PendingWorkAndReservesPreventDuplicateSpending()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(), Tanker, 2)]);
        environment.Reset(Scenario() with { InitialResources = 100 }, demand, new(50, []));
        var pending = new EconomyPendingAction(new(Guid.NewGuid(), new(EconomyActionKind.Produce, Station, 1)), 30);
        var context = Context(environment.Current, pending: [pending]);
        var decision = DemandOnly().Decide(context);
        Assert.Equal(Tanker, Assert.Single(decision.Actions).Action.ProductId);
        var unitPending = new EconomyPendingAction(decision.Actions[0], 20);
        Assert.Empty(DemandOnly().Decide(Context(context, pending: [pending, unitPending])).Actions);
        Assert.Empty(DemandOnly().Decide(Context(context, reserve: 51)).Actions);
        Assert.Empty(DemandOnly().Decide(Context(context, maximumActions: 0)).Actions);
    }

    /// <summary>Pending deployment reserves both its source and vehicle; another vehicle is prepared for the next source.</summary>
    [Fact]
    public void PendingDeploymentDoesNotReuseAVehicleOrSource()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        environment.Reset(Scenario() with
        {
            Units = new() { [ExtractorVehicle] = 1 }, Sources = [new(1000, 1), new(1000, 2)],
        }, new([new EconomyBuildingGoal(Guid.NewGuid(), Extractor, 2)]), new(1000, [1, 2]));
        var policy = DemandOnly();
        var first = policy.Decide(environment.Current);
        Assert.Equal(EconomyActionKind.Deploy, Assert.Single(first.Actions).Action.Kind);
        Assert.Equal(1, first.Actions[0].Action.SourceId);
        var context = Context(environment.Current, pending: [new(first.Actions[0], 0)]);
        Assert.Empty(policy.Decide(context).Actions);
        var next = policy.Decide(Context(context, reserve: 0));
        Assert.Equal(EconomyActionKind.Produce, Assert.Single(next.Actions).Action.Kind);
        Assert.Equal(ExtractorVehicle, next.Actions[0].Action.ProductId);
    }

    /// <summary>Nearest permitted expansion is bounded and automatically stops at the configured source count.</summary>
    [Fact]
    public void ExpansionHonorsPermissionsAndLimits()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        var step = Run(environment, Scenario() with
        {
            Sources = [new(10000, 1), new(10000, 7), new(10000, 2)],
        }, new([new EconomyUnitGoal(Guid.NewGuid(), Unit, 100)]), new(0, [2, 3]), new());
        var deployment = Assert.Single(step.Result!.Commands, command => command.Action.Kind == EconomyActionKind.Deploy);
        Assert.Equal(3, deployment.Action.SourceId);
        Assert.Equal(0, step.Result.Sources[0].ExtractorId);
        Assert.Equal(0, step.Result.Sources[1].ExtractorId);
    }

    /// <summary>Existing routes receive tankers even when new expansion is forbidden.</summary>
    [Fact]
    public void MaintainsExistingRouteWithoutExpansionPermission()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        environment.Reset(Scenario() with
        {
            Buildings = [new(Headquarters), new(Factory), new(Station), new(Extractor, Source: 1)],
        }, new([new EconomyUnitGoal(Guid.NewGuid(), Unit, 20)]), new(0, []));
        var action = Assert.Single(new ReferenceEconomyPolicy().Decide(environment.Current).Actions).Action;
        Assert.Equal(Tanker, action.ProductId);
        Assert.Equal(EconomyActionKind.Produce, action.Kind);
    }

    /// <summary>Normal production saves for a tanker, while an urgent request can still use the same limited budget.</summary>
    [Fact]
    public void SavesForOilWithoutBlockingUrgentDemand()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        var goal = new EconomyUnitGoal(Guid.NewGuid(), Unit, 20);
        environment.Reset(Scenario() with
        {
            InitialResources = 15,
            Buildings = [new(Headquarters), new(Factory), new(Station), new(Extractor, Source: 1)],
            Units = new() { [Tanker] = 1 },
        }, new([goal]), new(0, []));
        var policy = new ReferenceEconomyPolicy();
        Assert.Empty(policy.Decide(environment.Current).Actions);
        environment.SetDemand(new([goal with { Priority = EconomyGoalPriority.Urgent }]), new(0, []));
        Assert.Equal(Unit, Assert.Single(policy.Decide(environment.Current).Actions).Action.ProductId);
    }

    /// <summary>Pending research uses coverage and upgrade pricing follows the research instance's current level.</summary>
    [Fact]
    public void UsesActualUpgradeCostAndWaitsForPendingUpgrade()
    {
        var definitions = Catalog(Definitions().Products.Values, [new(40, 10, 65536), new(70, 10, 65536), new(90, 10, 65536)]);
        var environment = new EconomyTrainingEnvironment(definitions);
        environment.Reset(Scenario() with
        {
            InitialResources = 100, Buildings = [new(Headquarters), new(Factory), new(Research, Level: 1)],
        }, new([new EconomyUpgradeGoal(Guid.NewGuid(), 2, 1)]), new(40, []));
        var policy = DemandOnly();
        Assert.Empty(policy.Decide(environment.Current).Actions);
        var context = Context(environment.Current, reserve: 30);
        var intent = Assert.Single(policy.Decide(context).Actions);
        Assert.Equal(EconomyActionKind.Upgrade, intent.Action.Kind);
        Assert.Empty(policy.Decide(Context(context, pending: [new(intent, 70)])).Actions);
    }

    /// <summary>Source exhaustion triggers replacement on an allowed source instead of repeatedly deploying on the empty one.</summary>
    [Fact]
    public void ReplacesAnExhaustedRoute()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        environment.Reset(Scenario() with
        {
            Buildings = [new(Headquarters), new(Factory), new(Station), new(Extractor, Source: 1)],
            Units = new() { [ExtractorVehicle] = 1, [Tanker] = 2 },
            Sources = [new(0, 1), new(10000, 2)],
        }, new([new EconomyUnitGoal(Guid.NewGuid(), Unit, 20)]), new(0, [1, 2]));
        var action = Assert.Single(new ReferenceEconomyPolicy().Decide(environment.Current).Actions).Action;
        Assert.Equal(EconomyActionKind.Deploy, action.Kind);
        Assert.Equal(2, action.SourceId);
    }

    /// <summary>Optional economic upgrades improve conversion while demand is outstanding and stop at their ceiling.</summary>
    [Fact]
    public void UpgradesPowerStationWhileDemandIsInProgress()
    {
        var original = Definitions();
        var definitions = Catalog(original.Products.Values.Select(product => product.Id == Station
            ? product with { Upgradeable = true } : product), [new(40, 10, 65536), new(70, 10, 131072), new(90, 10, 196608)]);
        var environment = new EconomyTrainingEnvironment(definitions);
        var scenario = Scenario() with
        {
            Buildings = [new(Headquarters), new(Factory), new(Station), new(Extractor, Source: 1), new(Research)],
            Units = new() { [Tanker] = 2 },
        };
        var step = Run(environment, scenario, new([new EconomyUnitGoal(Guid.NewGuid(), Unit, 50)]), new(0, []), new());
        Assert.Equal(1, step.Fulfillment);
        Assert.Equal(1, step.Result!.Buildings.Single(building => building.DefinitionId == Station).Level);
        Assert.Single(step.Result.Commands, command => command.Action.Kind == EconomyActionKind.Upgrade);
    }

    /// <summary>Paused faction-wide upgrades resume for another affected instance even below the reserve.</summary>
    [Fact]
    public void ResumesCoveredFactionWideUpgrade()
    {
        var definitions = Catalog(Definitions().Products.Values.Select(product => product.Id == Factory
            ? product with { FactionWideLevel = true } : product));
        var environment = new EconomyTrainingEnvironment(definitions);
        var goal = new EconomyUpgradeGoal(Guid.NewGuid(), 4, 1);
        environment.Reset(Scenario() with { Buildings = [new(Headquarters), new(Factory), new(Research), new(Factory)] },
            new([goal]), new(0, []));
        environment.Step(new([new(Guid.NewGuid(), new(EconomyActionKind.Upgrade, ProducerId: 3, TargetId: 2))]));
        environment.Step(new([new(Guid.NewGuid(), new(EconomyActionKind.PauseUpgrade, TargetId: 2))]));
        environment.SetDemand(new([goal]), new(1000, []));
        Assert.Equal(0, environment.Current.GetProgress(goal.Id).Uncovered);
        var action = Assert.Single(DemandOnly().Decide(environment.Current).Actions).Action;
        Assert.Equal(EconomyActionKind.ResumeUpgrade, action.Kind);
        Assert.Equal(2, action.TargetId);
        Assert.Equal(EconomyActionStatus.Accepted, Assert.Single(environment.Step(new([new(Guid.NewGuid(), action)])).Context.Feedback).Status);
    }

    /// <summary>Queue saturation makes the controller choose another producer without exceeding desired totals.</summary>
    [Fact]
    public void UsesAnotherProducerWhenQueueIsFull()
    {
        var definitions = Catalog(Definitions().Products.Values, maximumQueueCount: 1);
        var environment = new EconomyTrainingEnvironment(definitions);
        environment.Reset(Scenario() with { Buildings = [new(Headquarters), new(Factory), new(Factory)] },
            new([new EconomyUnitGoal(Guid.NewGuid(), Unit, 3)]), new(0, []));
        var policy = DemandOnly();
        var first = policy.Decide(environment.Current);
        Assert.Equal(2, Assert.Single(first.Actions).Action.ProducerId);
        environment.Step(first);
        var second = policy.Decide(environment.Current);
        Assert.Equal(3, Assert.Single(second.Actions).Action.ProducerId);
        environment.Step(second);
        Assert.Empty(policy.Decide(environment.Current).Actions);
    }

    /// <summary>Impossible technology, missing instances and cyclic prerequisites terminate without issuing invalid commands.</summary>
    [Fact]
    public void UnreachableGoalsDoNotBlockFeasibleGoals()
    {
        var definitions = Catalog(Definitions().Products.Values.Select(product => product.Id == Research
            ? product with { ProducerId = Factory, RequiredLevel = 1 } : product));
        var environment = new EconomyTrainingEnvironment(definitions);
        environment.Reset(Scenario(), new([
            new EconomyUnitGoal(Guid.NewGuid(), Heavy, 1, EconomyGoalPriority.Urgent),
            new EconomyUpgradeGoal(Guid.NewGuid(), 999, 1),
            new EconomyUnitGoal(Guid.NewGuid(), Unit, 1),
        ]), new(0, []));
        Assert.Equal(Unit, Assert.Single(DemandOnly().Decide(environment.Current).Actions).Action.ProductId);
        environment.Reset(Scenario() with { MaximumTechnologyLevel = 0 },
            new([new EconomyUnitGoal(Guid.NewGuid(), Heavy, 1)]), new(0, []));
        Assert.Empty(DemandOnly().Decide(environment.Current).Actions);
    }

    /// <summary>Withdrawal stops new work; replaying fresh episodes produces identical commands and simulation results.</summary>
    [Fact]
    public void DemandReplacementAndIndependentEpisodesAreDeterministic()
    {
        var policy = new ReferenceEconomyPolicy();
        var environment = new EconomyTrainingEnvironment(Definitions());
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(), Unit, 30)]);
        var first = Run(environment, Scenario(), demand, new(0, [1]), policy);
        var second = Run(environment, Scenario(), demand, new(0, [1]), new());
        Assert.Equal(JsonSerializer.Serialize(first.Result), JsonSerializer.Serialize(second.Result));
        environment.Reset(Scenario(), demand, new(0, [1]));
        environment.Step(policy.Decide(environment.Current));
        environment.SetDemand(EconomyDemand.Empty, new(0, [1]));
        Assert.Empty(policy.Decide(environment.Current).Actions);
    }

    /// <summary>Rejects invalid policy limits at construction.</summary>
    [Fact]
    public void ValidatesOptions()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReferenceEconomyPolicy(new() { MaximumActiveSources = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReferenceEconomyPolicy(new() { TankersPerSource = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReferenceEconomyPolicy(new() { EconomicUpgradeLevel = -1 }));
    }

    /// <summary>Runs a full episode and requires every submitted action to pass host admission.</summary>
    private static EconomyTrainingStep Run(EconomyTrainingEnvironment environment, EconomyScenario scenario,
        EconomyDemand demand, EconomyConstraints constraints, ReferenceEconomyPolicy? policy)
    {
        var step = environment.Reset(scenario, demand, constraints);
        while (!step.IsTruncated)
        {
            var decision = policy?.Decide(step.Context) ?? EconomyDecision.Wait;
            step.Context.ValidateDecision(decision);
            step = environment.Step(decision);
            Assert.All(step.Context.Feedback, feedback => Assert.True(feedback.Status == EconomyActionStatus.Accepted, feedback.Reason));
        }

        return step;
    }

    /// <summary>Disables optional investments while preserving explicit production and technology demand.</summary>
    private static ReferenceEconomyPolicy DemandOnly() => new(new() { TankersPerSource = 0 });

    /// <summary>Creates a small production camp with enough time for oil-funded demand.</summary>
    private static EconomyScenario Scenario() => new()
    {
        MaximumTicks = 2000, DecisionIntervalTicks = 1, MaximumTechnologyLevel = 2,
        InitialResources = 1000, Buildings = [new(Headquarters), new(Factory)], Sources = [new(10000, 1)],
    };

    /// <summary>Creates a modified catalog while preserving the fixture's engine-independent rules.</summary>
    private static EconomyDefinitions Catalog(IEnumerable<EconomyProduct> products, EconomyUpgrade[]? upgrades = null,
        int maximumQueueCount = 99)
    {
        var original = Definitions();
        return new(products, upgrades ?? original.Upgrades, original.TicksPerSecond, original.StepsPerSecond,
            original.ResourceScale, original.TankCapacity, maximumQueueCount, "reference", original.Rules, original.Roles);
    }

    /// <summary>Builds a detached live-style context with optional pending reservations and changed limits.</summary>
    private static EconomyDecisionContext Context(EconomyDecisionContext original,
        EconomyPendingAction[]? pending = null, long? reserve = null, int? maximumActions = null) => new(
            original.Observation, original.Definitions, original.Rules with { MaximumActions = maximumActions ?? original.Rules.MaximumActions },
            original.Demand, new(reserve ?? original.Constraints.ResourceReserve, original.Constraints.AllowedExpansionSourceIds),
            pending ?? original.PendingActions);
}
