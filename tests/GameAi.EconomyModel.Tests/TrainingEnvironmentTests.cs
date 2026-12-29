using System.Text.Json;
using GameAi.EconomyModel;
using Xunit;
using static GameAi.EconomyModel.Tests.SearchFixture;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks episode transitions, admission, reward and equivalence to the existing full-run simulator.</summary>
public sealed class TrainingEnvironmentTests
{
    /// <summary>Mixed production, queue extensions, upgrades, deployment and income match complete-run execution exactly.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(20)]
    public void StepsMatchFullSimulation(int interval)
    {
        var original = Definitions();
        var definitions = new EconomyDefinitions(original.Products.Values.Select(product => product.Id == Headquarters
                ? product with { PassiveIncome = new(3, 11) } : product), original.Upgrades,
            3, 5, original.ResourceScale, original.TankCapacity, original.MaximumQueueCount, "training", original.Rules, original.Roles);
        var scenario = Scenario() with
        {
            DecisionIntervalTicks = interval,
            MaximumTicks = 403,
            Units = new() { [ExtractorVehicle] = 1, [Tanker] = 1 },
            Sources = [new(200, 3)],
        };
        EconomyAction[][] script =
        [
            [new(EconomyActionKind.Deploy, ExtractorVehicle, SourceId: 1),
                new(EconomyActionKind.Produce, Unit, 2, Quantity: 2),
                new(EconomyActionKind.Upgrade, ProducerId: 3, TargetId: 2)],
            [new(EconomyActionKind.PauseUpgrade, TargetId: 2), new(EconomyActionKind.Produce, Unit, 2)],
            [new(EconomyActionKind.ResumeUpgrade, TargetId: 2), new(EconomyActionKind.Produce, Station, 1)],
        ];
        var commands = script.SelectMany((actions, index) => actions.Select(action => new EconomyScriptStep(index * interval, action)));
        var expected = new EconomySimulation(definitions, scenario, new ScriptedEconomyPolicy(commands)).Run();
        var environment = new EconomyTrainingEnvironment(definitions);
        var step = environment.Reset(scenario, EconomyDemand.Empty, new(0, [1]));
        int index = 0;
        while (!step.IsTruncated)
        {
            step = environment.Step(index < script.Length ? Decision(script[index]) : EconomyDecision.Wait);
            index++;
        }

        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(step.Result));
        Assert.True(step.Result!.TankerIncome > 0);
        Assert.True(step.Result.PassiveIncome > 0);
        Assert.Contains(step.Result.Completions, completion => completion.ProductId == Unit);
    }

    /// <summary>Reward follows completed totals, never acceptance, queue coverage or surplus production.</summary>
    [Fact]
    public void RewardsCompletionAndClipsTheFinalStep()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        Guid goalId = Guid.NewGuid();
        var objective = new EconomyObjective { Requirements = [new(EconomyMeasure.ProducedUnits, 1, "12")] };
        var initial = environment.Reset(Scenario() with { MaximumTicks = 23, DecisionIntervalTicks = 6 },
            new([new EconomyUnitGoal(goalId, Unit, 1)]), new(0, []), objective);
        Assert.Equal(0, initial.Reward);
        Assert.Equal(0, initial.Fulfillment);

        var queued = environment.Step(Decision(new EconomyAction(EconomyActionKind.Produce, Unit, 2, Quantity: 2)));
        Assert.Equal(0, queued.Reward);
        Assert.Equal(2, queued.Context.GetProgress(goalId).Covered);
        Assert.False(queued.Context.GetProgress(goalId).IsComplete);
        Assert.Null(queued.Score);
        Assert.Null(queued.Result);
        var completed = environment.Step(EconomyDecision.Wait);
        Assert.Equal(1, completed.Reward);
        Assert.Equal(1, completed.Fulfillment);
        Assert.False(completed.IsTruncated);
        Assert.Equal(0, environment.Step(EconomyDecision.Wait).Reward);
        var final = environment.Step(EconomyDecision.Wait);
        Assert.Equal(23, final.Context.Observation.Tick);
        Assert.Equal(0, final.Reward);
        Assert.True(final.IsTruncated);
        Assert.True(final.Score!.Value.RequirementsMet);
        Assert.Equal(2, final.Result!.Units[Unit].Produced);
        Assert.Throws<InvalidOperationException>(() => environment.Step(EconomyDecision.Wait));
    }

    /// <summary>Every accepted action consumes the shared admission budget, including appended copies of an existing queue.</summary>
    [Fact]
    public void ReserveAndQueueExtensionsShareOneBudget()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        environment.Reset(Scenario() with { InitialResources = 55, DecisionIntervalTicks = 1 }, EconomyDemand.Empty, new(20, []));
        var first = environment.Step(Decision(new EconomyAction(EconomyActionKind.Produce, Unit, 2, Quantity: 2)));
        int? order = Assert.Single(first.Context.Feedback).OrderId;
        var second = environment.Step(Decision(new EconomyAction(EconomyActionKind.Produce, Unit, 2), new(EconomyActionKind.Produce, Unit, 2)));
        Assert.Equal(EconomyActionStatus.Accepted, second.Context.Feedback[0].Status);
        Assert.Equal(order, second.Context.Feedback[0].OrderId);
        Assert.Equal(EconomyActionStatus.Rejected, second.Context.Feedback[1].Status);
        Assert.Equal(3, Assert.Single(second.Context.Observation.Orders).RemainingCount);
        Assert.Equal(5, second.Context.SpendableResources);
        Assert.Empty(second.Context.PendingActions);
    }

    /// <summary>Accepted and rejected IDs remain idempotent after completion, demand withdrawal or changed constraints.</summary>
    [Fact]
    public void IntentIdsRemainStableForTheWholeEpisode()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        Guid goalId = Guid.NewGuid();
        environment.Reset(Scenario(), new([new EconomyUnitGoal(goalId, Unit, 1)]), new(0, []));
        var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Produce, Unit, 2), goalId);
        var accepted = environment.Step(new([intent]));
        environment.SetDemand(EconomyDemand.Empty, new(2000, []));
        var repeated = environment.Step(new([intent]));
        Assert.Equal(accepted.Context.Feedback, repeated.Context.Feedback);
        Assert.Equal(1, repeated.Context.Observation.Units[Unit].Produced);

        var rejected = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Produce, Unit, 2));
        Assert.Equal(EconomyActionStatus.Rejected, Assert.Single(environment.Step(new([rejected])).Context.Feedback).Status);
        environment.SetDemand(EconomyDemand.Empty, new(0, []));
        Assert.Equal(EconomyActionStatus.Rejected, Assert.Single(environment.Step(new([rejected])).Context.Feedback).Status);
        var fresh = environment.Step(new([rejected with { Id = Guid.NewGuid() }]));
        Assert.Equal(2, fresh.Context.Observation.Units[Unit].Produced);
        Assert.Empty(environment.Step(EconomyDecision.Wait).Context.Feedback);
    }

    /// <summary>Batch programming errors do not partially execute valid commands placed before the bad intent.</summary>
    [Fact]
    public void InvalidBatchLeavesStateUntouched()
    {
        var environment = new EconomyTrainingEnvironment(Definitions(), maximumActions: 2);
        environment.Reset(Scenario(), EconomyDemand.Empty, new(0, []));
        var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Wait));
        environment.Step(new([intent]));
        var before = environment.Current;
        Assert.Throws<ArgumentException>(() => environment.Step(new([
            new(Guid.NewGuid(), new(EconomyActionKind.Produce, Unit, 2)),
            intent with { Action = new(EconomyActionKind.Produce, Unit, 2) },
        ])));
        Assert.Throws<ArgumentException>(() => environment.Step(Decision(
            new(EconomyActionKind.Wait), new(EconomyActionKind.Wait), new(EconomyActionKind.Wait))));
        Assert.Same(before, environment.Current);
        Assert.Empty(environment.Step(EconomyDecision.Wait).Context.Observation.Units);
    }

    /// <summary>Model prerequisites and expansion permissions reject unavailable actions without aborting the transition.</summary>
    [Fact]
    public void InvalidActionsReturnFeedbackAndValidActionsStillRun()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        environment.Reset(Scenario() with { Units = new() { [ExtractorVehicle] = 1 } }, EconomyDemand.Empty, new(0, []));
        var step = environment.Step(Decision(
            new(EconomyActionKind.Produce, Heavy, 2),
            new(EconomyActionKind.Produce, Unit, 99),
            new(EconomyActionKind.Deploy, ExtractorVehicle, SourceId: 1),
            new(EconomyActionKind.Produce, Unit, 2)));
        Assert.All(step.Context.Feedback.Take(3), feedback =>
        {
            Assert.Equal(EconomyActionStatus.Rejected, feedback.Status);
            Assert.False(string.IsNullOrWhiteSpace(feedback.Reason));
        });
        Assert.Equal(EconomyActionStatus.Accepted, step.Context.Feedback[3].Status);
        Assert.Equal(1, step.Context.Observation.Units[Unit].Produced);
        Assert.Equal(1, step.Context.Observation.Units[ExtractorVehicle].Available);
        environment.SetDemand(EconomyDemand.Empty, new(2000, [1]));
        var deployed = environment.Step(Decision(new EconomyAction(EconomyActionKind.Deploy, ExtractorVehicle, SourceId: 1)));
        Assert.Equal(EconomyActionStatus.Accepted, Assert.Single(deployed.Context.Feedback).Status);
    }

    /// <summary>Upgrades use the research level price, remain committed while paused, and can resume below reserve.</summary>
    [Fact]
    public void UpgradeAdmissionUsesResearchCostAndRetainsPausedCommitment()
    {
        var original = Definitions();
        var definitions = new EconomyDefinitions(original.Products.Values, [new(40, 10, 65536), new(70, 10, 65536)],
            1, 1, 10, 10, 99, "upgrades", original.Rules);
        var environment = new EconomyTrainingEnvironment(definitions);
        var scenario = Scenario() with
        {
            Buildings = [new(Headquarters), new(Factory), new(Research, Level: 1)],
            InitialResources = 100,
            DecisionIntervalTicks = 1,
        };
        environment.Reset(scenario, EconomyDemand.Empty, new(40, []));
        var upgrade = new EconomyAction(EconomyActionKind.Upgrade, ProducerId: 3, TargetId: 2);
        Assert.Equal(EconomyActionStatus.Rejected, Assert.Single(environment.Step(Decision(upgrade)).Context.Feedback).Status);
        environment.SetDemand(EconomyDemand.Empty, new(30, []));
        var accepted = environment.Step(Decision(upgrade));
        Assert.Equal(69, accepted.Context.CommittedResources);
        Assert.Equal(0, accepted.Context.SpendableResources);
        var paused = environment.Step(Decision(new EconomyAction(EconomyActionKind.PauseUpgrade, TargetId: 2)));
        Assert.Equal(69, paused.Context.CommittedResources);
        environment.SetDemand(EconomyDemand.Empty, new(200, []));
        var resumed = environment.Step(Decision(new EconomyAction(EconomyActionKind.ResumeUpgrade, TargetId: 2)));
        Assert.Equal(EconomyActionStatus.Accepted, Assert.Single(resumed.Context.Feedback).Status);
        Assert.Equal(68, resumed.Context.CommittedResources);
    }

    /// <summary>Changing goals creates no artificial reward and does not cancel accepted production.</summary>
    [Fact]
    public void DemandReplacementDoesNotRewardTheReplacement()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        Guid goalId = Guid.NewGuid();
        environment.Reset(Scenario() with { DecisionIntervalTicks = 5 }, new([new EconomyUnitGoal(goalId, Unit, 2)]), new(0, []));
        var initial = environment.Current;
        environment.Step(Decision(new EconomyAction(EconomyActionKind.Produce, Unit, 2, Quantity: 2)));
        environment.SetDemand(EconomyDemand.Empty, new(0, []));
        var completed = environment.Step(EconomyDecision.Wait);
        Assert.Equal(0, completed.Reward);
        Assert.Equal(1, completed.Context.Observation.Units[Unit].Produced);
        Assert.Empty(initial.Observation.Units);
        Assert.Equal(0, initial.Observation.Tick);
        Assert.Empty(initial.Observation.Orders);
    }

    /// <summary>Reset drops the old ledger and snapshots caller-owned collections, including the terminal objective.</summary>
    [Fact]
    public void ResetStartsAnIndependentCapturedEpisode()
    {
        var environment = new EconomyTrainingEnvironment(Definitions());
        var scenario = Scenario() with { MaximumTicks = 10 };
        var objective = new EconomyObjective { Terms = [new(EconomyMeasure.Resources, 1)] };
        var decision = Decision(new EconomyAction(EconomyActionKind.Produce, Unit, 2));
        environment.Reset(scenario, EconomyDemand.Empty, new(0, []), objective);
        scenario.Buildings[1] = new(Station);
        scenario.Units[Unit] = 100;
        objective.Terms[0] = new(EconomyMeasure.Resources, 999);
        var final = environment.Step(decision);
        Assert.Equal(1, final.Result!.Units[Unit].Available);
        Assert.Equal(990, final.Score!.Value.Value);
        environment.Reset(Scenario() with { MaximumTicks = 10 }, EconomyDemand.Empty, new(0, []));
        Assert.Empty(environment.Current.Feedback);
        Assert.Empty(environment.Current.Observation.Units);
        Assert.Equal(1, environment.Step(decision).Result!.Units[Unit].Available);
    }

    /// <summary>Workers sharing only immutable definitions produce equal results and independent intent ledgers.</summary>
    [Fact]
    public async Task ParallelEpisodesAreDeterministicAndIsolated()
    {
        var definitions = Definitions();
        var decision = Decision(new EconomyAction(EconomyActionKind.Produce, Unit, 2));
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            var environment = new EconomyTrainingEnvironment(definitions);
            var step = environment.Reset(Scenario(), EconomyDemand.Empty, new(0, []));
            while (!step.IsTruncated)
            {
                step = environment.Step(decision);
            }
            return JsonSerializer.Serialize(step.Result);
        })));
        Assert.All(results, result => Assert.Equal(results[0], result));
    }

    /// <summary>Cancellation before a step leaves it reusable, and lifecycle misuse is rejected clearly.</summary>
    [Fact]
    public void LifecycleAndCancellationAreExplicit()
    {
        var environment = new EconomyTrainingEnvironment(Definitions(), maximumActions: 0);
        Assert.Throws<InvalidOperationException>(() => environment.Step(EconomyDecision.Wait));
        environment.Reset(Scenario(), EconomyDemand.Empty, new(0, []));
        Assert.Throws<OperationCanceledException>(() => environment.Step(EconomyDecision.Wait, new(true)));
        Assert.Equal(0, environment.Current.Observation.Tick);
        Assert.Equal(10, environment.Step(EconomyDecision.Wait).Context.Observation.Tick);
        Assert.Throws<ArgumentException>(() => environment.Reset(Scenario() with { DecisionIntervalTicks = 0 }, EconomyDemand.Empty, new(0, [])));
        Assert.Equal(20, environment.Step(EconomyDecision.Wait).Context.Observation.Tick);
    }

    /// <summary>Creates an initially funded economy with stable headquarters, factory and research instance IDs.</summary>
    private static EconomyScenario Scenario() => new()
    {
        Buildings = [new(Headquarters), new(Factory), new(Research)],
        InitialResources = 1000,
        MaximumTicks = 100,
        DecisionIntervalTicks = 10,
        MaximumTechnologyLevel = 1,
        Sources = [new(100, 3)],
    };

    /// <summary>Wraps newly submitted actions in distinct episode-local intent identities.</summary>
    private static EconomyDecision Decision(params EconomyAction[] actions) =>
        new(actions.Select(action => new EconomyActionIntent(Guid.NewGuid(), action)));
}
