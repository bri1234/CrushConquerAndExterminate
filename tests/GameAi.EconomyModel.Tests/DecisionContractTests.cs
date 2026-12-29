using GameAi.EconomyModel;
using Xunit;

namespace GameAi.EconomyModel.Tests;

/// <summary>Verifies shared economic demand, commitment and execution-feedback semantics without a bot or network.</summary>
public sealed class DecisionContractTests
{
    private static readonly Guid GoalId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid IntentId = Guid.Parse("00000000-0000-0000-0000-000000000002");

    /// <summary>Repeated desired totals count current, queued and not-yet-observed production exactly once.</summary>
    [Fact]
    public void DesiredTotalsSurviveQueueLatencyWithoutDuplicateDemand()
    {
        var demand = Units(12);
        var observation = Observe(units: new() { [SearchFixture.Unit] = new(Initial: 7) },
            orders: [new(1, 2, SearchFixture.Unit, 3, 10, 0, null, false)]);
        Assert.Equal(2, Context(observation, demand).GetProgress(GoalId).Uncovered);

        var pending = Produce(SearchFixture.Unit, 2, 20);
        var waiting = Context(observation, demand, [pending]);
        Assert.Equal(0, waiting.GetProgress(GoalId).Uncovered);
        Assert.False(waiting.GetProgress(GoalId).IsComplete);
        Assert.Equal(50, waiting.CommittedResources);

        // The extra copies are merged into the same order; the host retires pending only after this change.
        var accepted = Context(observation with
        {
            Orders = [new(1, 2, SearchFixture.Unit, 5, 10, 0, null, false)]
        }, demand);
        Assert.Equal(waiting.GetProgress(GoalId), accepted.GetProgress(GoalId));
        Assert.Equal(waiting.CommittedResources, accepted.CommittedResources);
    }

    /// <summary>Losses reopen a desired stock instead of being hidden by historical production counts.</summary>
    [Fact]
    public void LossesReopenDemand()
    {
        var complete = Context(Observe(units: new() { [SearchFixture.Unit] = new(Produced: 12) }), Units(12));
        var damaged = Context(Observe(units: new() { [SearchFixture.Unit] = new(Produced: 12, Lost: 4) }), Units(12));
        Assert.True(complete.GetProgress(GoalId).IsComplete);
        Assert.Equal(4, damaged.GetProgress(GoalId).Uncovered);
    }

    /// <summary>Withdrawing a goal neither cancels production nor releases its unobserved commitment.</summary>
    [Fact]
    public void WithdrawalRetainsCommitments()
    {
        var pending = Produce(SearchFixture.Unit, 2, 20);
        var context = Context(Observe(), EconomyDemand.Empty, [pending]);
        Assert.Empty(context.Demand.Goals);
        Assert.Equal(20, context.CommittedResources);
        context.ValidateDecision(new([pending.Intent]));
        Assert.Throws<ArgumentException>(() => context.GetProgress(GoalId));
        Assert.Throws<ArgumentException>(() => context.ValidateDecision(new([
            pending.Intent with { Id = Guid.NewGuid() }
        ])));
    }

    /// <summary>All future copies and paused upgrades remain financial obligations.</summary>
    [Fact]
    public void BudgetIncludesQueueTailPausedUpgradeAndPendingWork()
    {
        var observation = Observe(resources: 200, orders:
        [
            new(1, 2, SearchFixture.Unit, 3, 4, 0, null, false),
            new(2, 3, SearchFixture.Factory, 1, 30, 0, 2, true),
        ]);
        var context = Context(observation, Units(12), [Produce(SearchFixture.Unit, 2, 20)], reserve: 50);
        Assert.Equal(74, context.CommittedResources);
        Assert.Equal(76, context.SpendableResources);
        Assert.True(context.CanCommit(76));
        Assert.False(context.CanCommit(77));
    }

    /// <summary>Urgency does not bypass a reserve; waiting and zero-cost work remain possible.</summary>
    [Fact]
    public void UrgencyDoesNotBypassReserve()
    {
        var demand = new EconomyDemand([new EconomyUnitGoal(GoalId, SearchFixture.Unit, 12, EconomyGoalPriority.Urgent)]);
        var context = Context(Observe(resources: 10), demand, reserve: 100);
        Assert.Equal(0, context.SpendableResources);
        Assert.True(context.CanCommit(0));
        Assert.False(context.CanCommit(1));
        context.ValidateDecision(EconomyDecision.Wait);
        Assert.Throws<ArgumentOutOfRangeException>(() => context.CanCommit(-1));
    }

    /// <summary>Building production may cover both a building goal and its automatically granted tanker.</summary>
    [Fact]
    public void GrantedUnitsCountTowardCoverage()
    {
        var buildingGoalId = Guid.NewGuid();
        var demand = new EconomyDemand([
            new EconomyUnitGoal(GoalId, SearchFixture.Tanker, 1),
            new EconomyBuildingGoal(buildingGoalId, SearchFixture.Station, 1),
        ]);
        var context = Context(Observe(orders: [new(1, 1, SearchFixture.Station, 1, 30, 0, null, false)]), demand);
        Assert.Equal(0, context.GetProgress(GoalId).Uncovered);
        Assert.Equal(0, context.GetProgress(buildingGoalId).Uncovered);
        Assert.False(context.GetProgress(buildingGoalId).IsComplete);
    }

    /// <summary>Pending deployment covers one building but consumes the existing vehicle once observed.</summary>
    [Fact]
    public void DeploymentReservesVehicleAndCoversBuilding()
    {
        var buildingGoalId = Guid.NewGuid();
        var demand = new EconomyDemand([
            new EconomyUnitGoal(GoalId, SearchFixture.ExtractorVehicle, 1),
            new EconomyBuildingGoal(buildingGoalId, SearchFixture.Extractor, 1),
        ]);
        var pending = new EconomyPendingAction(new(IntentId,
            new(EconomyActionKind.Deploy, SearchFixture.ExtractorVehicle, SourceId: 1)), 0);
        var context = Context(Observe(units: new() { [SearchFixture.ExtractorVehicle] = new(Initial: 1) }), demand, [pending]);
        Assert.Equal(1, context.GetProgress(GoalId).Uncovered);
        Assert.Equal(0, context.GetProgress(buildingGoalId).Uncovered);
    }

    /// <summary>A paused upgrade is covered and resuming it creates neither another level nor another reservation.</summary>
    [Fact]
    public void ResumeDoesNotDuplicateAnUpgrade()
    {
        var demand = new EconomyDemand([new EconomyUpgradeGoal(GoalId, 2, 2)]);
        var observation = Observe(orders: [new(1, 3, SearchFixture.Factory, 1, 30, 0, 2, true)]);
        var pending = new EconomyPendingAction(new(IntentId, new(EconomyActionKind.ResumeUpgrade, TargetId: 2), GoalId), 0);
        var context = Context(observation, demand, [pending]);
        Assert.Equal(new EconomyGoalProgress(0, 1, 2), context.GetProgress(GoalId));
        Assert.Equal(30, context.CommittedResources);
    }

    /// <summary>Missing upgrade targets are reported unavailable and expired deadlines remain preferences.</summary>
    [Fact]
    public void MissingTargetsAndExpiredDeadlinesHaveExplicitSemantics()
    {
        var demand = new EconomyDemand([new EconomyUpgradeGoal(GoalId, 99, 1, DeadlineTick: 5)]);
        var missing = Context(Observe() with { Tick = 10 }, demand).GetProgress(GoalId);
        Assert.False(missing.IsAvailable);
        Assert.False(missing.IsComplete);
        Assert.Equal(0, missing.Uncovered);

        var overdue = new EconomyDemand([new EconomyUnitGoal(GoalId, SearchFixture.Unit, 1, DeadlineTick: 5)]);
        Assert.Equal(1, Context(Observe() with { Tick = 10 }, overdue).GetProgress(GoalId).Uncovered);
    }

    /// <summary>Goal lists are totals, so duplicate targets or identities must not be silently accumulated.</summary>
    [Fact]
    public void RejectsDuplicateTargetsAndGoalIds()
    {
        Assert.Throws<ArgumentException>(() => new EconomyDemand([
            new EconomyUnitGoal(GoalId, SearchFixture.Unit, 5),
            new EconomyUnitGoal(Guid.NewGuid(), SearchFixture.Unit, 6),
        ]));
        Assert.Throws<ArgumentException>(() => new EconomyDemand([
            new EconomyUnitGoal(GoalId, SearchFixture.Unit, 5),
            new EconomyBuildingGoal(GoalId, SearchFixture.Factory, 1),
        ]));
    }

    /// <summary>Invalid catalog targets and levels fail before any policy decision is made.</summary>
    [Fact]
    public void RejectsWrongGoalKindsAndTechnologyLevels()
    {
        Assert.Throws<ArgumentException>(() => Context(Observe(), new([new EconomyUnitGoal(GoalId, SearchFixture.Factory, 1)])));
        Assert.Throws<ArgumentException>(() => Context(Observe(), new([new EconomyBuildingGoal(GoalId, 999, 1)])));
        Assert.Throws<ArgumentException>(() => Context(Observe(), new([new EconomyUpgradeGoal(GoalId, 2, 3)])));
        Assert.Throws<ArgumentException>(() => new EconomyDemand([new EconomyUnitGoal(GoalId, SearchFixture.Unit, -1)]));
        Assert.Throws<ArgumentException>(() => new EconomyDemand([new EconomyUnitGoal(Guid.Empty, SearchFixture.Unit, 1)]));
    }

    /// <summary>Caller mutation cannot change a context, demand, constraints or decision already handed to a policy.</summary>
    [Fact]
    public void ContextAndDecisionDetachCollections()
    {
        var units = new Dictionary<int, EconomyUnitCount> { [SearchFixture.Unit] = new(Initial: 7) };
        EconomyBuilding[] buildings = [new(1, SearchFixture.Factory, 0)];
        EconomyGoal[] goals = [new EconomyUnitGoal(GoalId, SearchFixture.Unit, 12)];
        var pending = Produce(SearchFixture.Unit, 1, 10);
        EconomyPendingAction[] pendingList = [pending];
        int[] sources = [1];
        var observation = Observe(units: units) with { Buildings = buildings };
        var context = new EconomyDecisionContext(observation, SearchFixture.Definitions(), new(2, 10, 2),
            new(goals), new(0, sources), pendingList);
        EconomyActionIntent[] actions = [pending.Intent];
        var decision = new EconomyDecision(actions);

        units.Clear();
        buildings[0] = new(99, SearchFixture.Headquarters, 0);
        goals[0] = new EconomyUnitGoal(GoalId, SearchFixture.Unit, 100);
        pendingList[0] = pending with { ReservedResources = 999 };
        sources[0] = 999;
        actions[0] = pending.Intent with { Id = Guid.NewGuid() };

        Assert.Equal(4, context.GetProgress(GoalId).Uncovered);
        Assert.Equal(1, context.Observation.Buildings[0].Id);
        Assert.Equal(10, context.CommittedResources);
        Assert.Contains(1, context.Constraints.AllowedExpansionSourceIds);
        Assert.Equal(IntentId, decision.Actions[0].Id);
    }

    /// <summary>Rejection releases pending reservations, while acceptance may still precede observation.</summary>
    [Fact]
    public void FeedbackDistinguishesAcceptanceFromCompletion()
    {
        var pending = Produce(SearchFixture.Unit, 1, 10);
        var accepted = Context(Observe(), Units(1), [pending], feedback: [new(IntentId, EconomyActionStatus.Accepted, OrderId: 1)]);
        Assert.Equal(0, accepted.GetProgress(GoalId).Uncovered);
        Assert.False(accepted.GetProgress(GoalId).IsComplete);

        var rejected = Context(Observe(), Units(1), feedback: [new(IntentId, EconomyActionStatus.Rejected, "producer lost")]);
        Assert.Equal(0, rejected.CommittedResources);
        Assert.Equal(1, rejected.GetProgress(GoalId).Uncovered);
        Assert.Throws<ArgumentException>(() => Context(Observe(), Units(1), [pending],
            feedback: [new(IntentId, EconomyActionStatus.Rejected, "producer lost")]));
        Assert.Throws<ArgumentException>(() => Context(Observe(), Units(1),
            feedback: [new(IntentId, EconomyActionStatus.Deferred, "waiting")]));
    }

    /// <summary>Site clearance creates neither promised products nor spending reservations before submission.</summary>
    [Fact]
    public void WaitingForPlacementDoesNotCoverDemandOrReserveResources()
    {
        var feedback = new EconomyActionFeedback(IntentId, EconomyActionStatus.WaitingForPlacement, "clearing own units");
        var context = Context(Observe(), Units(1), feedback: [feedback]);
        Assert.Equal(0, context.CommittedResources);
        Assert.Equal(1, context.GetProgress(GoalId).Uncovered);
        Assert.Throws<ArgumentException>(() => Context(Observe(), Units(1), [Produce(SearchFixture.Unit, 1, 10)],
            feedback: [feedback]));
    }

    /// <summary>Zero action budgets permit waiting, and pending intent payloads cannot be replaced.</summary>
    [Fact]
    public void ValidatesDecisionBudgetAndStableIntentPayload()
    {
        var pending = Produce(SearchFixture.Unit, 1, 10);
        var context = Context(Observe(), Units(2), [pending]);
        context.ValidateDecision(new([pending.Intent]));
        Assert.Throws<ArgumentException>(() => context.ValidateDecision(new([
            pending.Intent with { Action = pending.Intent.Action with { Quantity = 2 } }
        ])));
        Assert.Throws<ArgumentException>(() => new EconomyDecision([pending.Intent, pending.Intent]));
        var noActions = new EconomyDecisionContext(Observe(), SearchFixture.Definitions(), new(2, 10, 0), Units(2), new(0, []));
        noActions.ValidateDecision(EconomyDecision.Wait);
        Assert.Throws<ArgumentException>(() => noActions.ValidateDecision(new([pending.Intent])));
    }

    /// <summary>Expansion must be explicitly permitted and use known observed sources.</summary>
    [Fact]
    public void ExpansionRequiresPermission()
    {
        var decision = new EconomyDecision([new(IntentId, new(EconomyActionKind.Deploy, SearchFixture.ExtractorVehicle, SourceId: 1))]);
        var allowed = new EconomyDecisionContext(Observe(), SearchFixture.Definitions(), new(2, 10, 2), EconomyDemand.Empty, new(0, [1]));
        allowed.ValidateDecision(decision);
        Assert.Throws<ArgumentException>(() => Context(Observe(), EconomyDemand.Empty).ValidateDecision(decision));
        Assert.Throws<ArgumentException>(() => new EconomyDecisionContext(Observe(), SearchFixture.Definitions(),
            new(2, 10, 2), EconomyDemand.Empty, new(0, [999])));
        Assert.Throws<ArgumentException>(() => allowed.ValidateDecision(new([
            new(IntentId, new(EconomyActionKind.Deploy, SearchFixture.ExtractorVehicle))
        ])));
    }

    /// <summary>Contract validation rejects malformed commands before they reach a runtime adapter.</summary>
    [Fact]
    public void RejectsMissingActionIdsAndInvalidQuantities()
    {
        Assert.Throws<ArgumentException>(() => new EconomyDecision([new(IntentId, new(EconomyActionKind.Produce, SearchFixture.Unit))]));
        Assert.Throws<ArgumentException>(() => new EconomyDecision([new(IntentId, new(EconomyActionKind.Upgrade, ProducerId: 3))]));
        Assert.Throws<ArgumentException>(() => new EconomyDecision([new(IntentId,
            new(EconomyActionKind.Deploy, SearchFixture.ExtractorVehicle, Quantity: 2, SourceId: 1))]));
    }

    /// <summary>A faction-wide upgrade covers every instance of that building definition, even when paused.</summary>
    [Fact]
    public void FactionWideUpgradeCoversOtherInstances()
    {
        var original = SearchFixture.Definitions();
        var definitions = new EconomyDefinitions(original.Products.Values.Select(product =>
                product.Id == SearchFixture.Factory ? product with { FactionWideLevel = true } : product),
            original.Upgrades, original.TicksPerSecond, original.StepsPerSecond, original.ResourceScale,
            original.TankCapacity, original.MaximumQueueCount, original.Identity, original.Rules);
        var observation = Observe(orders: [new(1, 3, SearchFixture.Factory, 1, 30, 0, 2, true)]);
        observation = observation with { Buildings = [.. observation.Buildings, new(4, SearchFixture.Factory, 0)] };
        var context = new EconomyDecisionContext(observation, definitions, new(2, 10, 2),
            new([new EconomyUpgradeGoal(GoalId, 4, 1)]), new(0, []));
        Assert.Equal(new EconomyGoalProgress(0, 1, 1), context.GetProgress(GoalId));
    }

    /// <summary>Different players can reuse a catalog and goal IDs without sharing demand or reservations.</summary>
    [Fact]
    public void PlayerContextsAreIndependent()
    {
        var definitions = SearchFixture.Definitions();
        var first = new EconomyDecisionContext(Observe(), definitions, new(2, 10, 2), Units(2), new(0, []), [Produce(SearchFixture.Unit, 2, 20)]);
        var second = new EconomyDecisionContext(Observe(), definitions, new(2, 10, 2), Units(2), new(0, []));
        Assert.Equal(0, first.GetProgress(GoalId).Uncovered);
        Assert.Equal(2, second.GetProgress(GoalId).Uncovered);
        Assert.Equal(20, first.CommittedResources - second.CommittedResources);
    }

    /// <summary>Creates an observation with stable producer IDs and one known oil source.</summary>
    private static EconomyObservation Observe(long resources = 100, Dictionary<int, EconomyUnitCount>? units = null,
        EconomyOrderView[]? orders = null) => new(0, resources,
        [new(1, SearchFixture.Headquarters, 0), new(2, SearchFixture.Factory, 0), new(3, SearchFixture.Research, 0)],
        units ?? [], orders ?? [], [new(1, 1000, 10, 0, false, 0)]);

    /// <summary>Creates the current desired unit stock.</summary>
    private static EconomyDemand Units(int count) => new([new EconomyUnitGoal(GoalId, SearchFixture.Unit, count)]);

    /// <summary>Creates a pending unit-production intent using the shared goal and intent IDs.</summary>
    private static EconomyPendingAction Produce(int product, int count, long cost) =>
        new(new(IntentId, new(EconomyActionKind.Produce, product, 2, count), GoalId), cost);

    /// <summary>Creates a context with optional unobserved commitments and a protected reserve.</summary>
    private static EconomyDecisionContext Context(EconomyObservation observation, EconomyDemand demand,
        EconomyPendingAction[]? pending = null, long reserve = 0, EconomyActionFeedback[]? feedback = null) =>
        new(observation, SearchFixture.Definitions(), new(2, 10, 4), demand, new(reserve, []), pending, feedback);
}
