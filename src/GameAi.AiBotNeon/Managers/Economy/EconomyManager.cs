/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Enums;
using GameAi.AiBotNeon.Managers.Demand;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Managers.Economy;

/// <summary>Ranks and executes economic actions using the trained network and shared camp placement.</summary>
/// <param name="opening">The manager deploying the starting producers.</param>
/// <param name="demand">The complete production-goal publisher.</param>
/// <param name="decisionIntervalTicks">The player's actual think interval.</param>
public sealed partial class EconomyManager(OpeningManager opening, DemandManager demand, int decisionIntervalTicks, NeuralEconomyModel? model = null) : GameManager
{
    /// <summary>Optionally selects a legal alternative for a matched offline trial.</summary>
    public Func<EconomyDecisionContext, IReadOnlyList<EconomyActionCandidate>, int, int>? DecisionOverride { get; set; }

    /// <summary>Uses NN5 source identities instead of the inherited local expansion radius.</summary>
    public bool UseSpatialSourcePermissions { get; set; }
    /// <summary>Notifies NN5 when paid or deployed extraction work commits its selected source.</summary>
    public Action<int>? ExpansionCommitted { get; set; }

    private EconomyDefinitions? _definitions;
    private GameEconomyAdapter? _adapter;
    private NeuralEconomyPolicy? _policy;
    private int? _idleSince;
    /// <summary>Gets conservative online feedback for isolated income investments.</summary>
    public EconomicLearning Learning { get; } = new();

    /// <summary>Gets or sets an explicit offline teacher; ordinary players leave this null and always use the network.</summary>
    public IEconomyDecisionPolicy? TrainingPolicy { get; set; }

    /// <summary>Gets or sets an offline observation sink which never participates in action selection.</summary>
    public Action<EconomyDecisionContext, IReadOnlyList<EconomyActionCandidate>, EconomyDecision>? DecisionObserver { get; set; }

    /// <summary>Gets the placement and clearance state retained for this player.</summary>
    public NeonBuildingPlacement Placement { get; } = new(opening);

    /// <summary>Gets the number of network parameters in the embedded model.</summary>
    public int ParameterCount => (model ?? NeonEconomyModel.Instance).ParameterCount;

    /// <summary>Gets accepted economic submissions, excluding opening and clearance movement.</summary>
    public int AcceptedActions { get; private set; }

    /// <summary>Gets construction decisions deferred while own units leave their selected site.</summary>
    public int WaitingForPlacementActions { get; private set; }

    /// <summary>Gets immediate rejections and failed effects, counted once through the next snapshot.</summary>
    public int RejectedActions { get; private set; }

    /// <summary>Gets the last detached economy snapshot, or null before an operational headquarters permits economic decisions.</summary>
    public EconomyDecisionContext? LastContext { get; private set; }
    /// <summary>Gets the reasons observed producers have no active military production.</summary>
    public IReadOnlyList<ProductionStatus> IdleProduction { get; private set; } = [];
    /// <summary>Counts economic decisions with an actionable funded military producer but no selected action.</summary>
    public int FundedIdleDecisions { get; private set; }
    /// <summary>Counts observed economic decisions for interpreting the idle counter.</summary>
    public int ProductionDecisions { get; private set; }

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        _definitions = GameEconomyDefinitions.Capture(world);
        NeuralEconomyModel selectedModel = model ?? NeonEconomyModel.Instance;
        _policy = new(selectedModel);
        _adapter = new(world.PlayerId, _definitions, Placement);
        if (_resumeAdapter is { } saved) { _adapter.RestoreState(saved); _resumeAdapter = null; }
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands)
    {
        Placement.BeginDecision(world.CurrentTick);
        if (!opening.CanRunEconomy(world) || _adapter is null || _definitions is null || _policy is null)
        {
            return;
        }

        if (opening.Placement is not null) Placement.ClearBlockedOilRoute(world, commands);

        var headquarters = world.OwnStructureObservations.FirstOrDefault(building =>
            building.DefinitionId == _definitions.Roles[BuildOrderRoles.Headquarters] &&
            building.State == StructureState.Operational);
        var allowed = world.VisibleOilPatchObservations.Where(source => headquarters is not null &&
            !source.IsBurning && source.OilContent > 0 &&
            (UseSpatialSourcePermissions || GameEconomyGeometry.DistanceInTiles(headquarters.Position, source.Position) <= GameStrategyObservation.ExpansionRadiusInTiles) &&
            (demand.AllowedExpansionSourceIds is null || demand.AllowedExpansionSourceIds.Contains(source.Id)) &&
            (!source.IsOccupied || world.OwnStructureObservations.Any(building =>
                building.DefinitionId == _definitions.Roles[BuildOrderRoles.OilExtractor] &&
                GameEconomyGeometry.SameTile(building.Position, source.Position))))
            .Select(source => _adapter.Observations.Identify(source.Id));

        EconomyDecisionContext context = _adapter.Capture(world, demand.Demand, new(demand.ResourceReserve, allowed), decisionIntervalTicks);
        LastContext = context;
        Learning.Observe(context);
        RejectedActions += context.Feedback.Count(feedback => feedback.Status == EconomyActionStatus.Rejected);
        IReadOnlyList<EconomyActionCandidate> candidates = _adapter.Candidates(world, context, (model ?? NeonEconomyModel.Instance).IsLegacy);
        IdleProduction = ProductionStatus.Capture(context, candidates);
        EconomyDecision decision = TrainingPolicy?.Decide(context) ?? _policy.Decide(context, candidates, candidate => Learning.Correction(context, candidate));
        if (TrainingPolicy is null && decision.Actions.Count == 0 && context.Observation.Orders.Count == 0 && context.PendingActions.Count == 0)
        {
            _idleSince ??= world.CurrentTick;
            var productive = candidates.Where(candidate => candidate.Action?.Kind is EconomyActionKind.Produce or EconomyActionKind.Deploy or EconomyActionKind.Upgrade).ToArray();
            if (world.CurrentTick - _idleSince >= 60 * _definitions.TicksPerSecond && productive.Length > 0)
            {
                var network = model ?? NeonEconomyModel.Instance;
                decision = productive.MaxBy(candidate => network.Score(EconomyFeatureEncoder.Encode(context, candidate, network.FeatureCount)))!.Decide();
                Learning.Experience.Record("production-wait", world.CurrentTick, -1);
                _idleSince = world.CurrentTick;
            }
        }
        else _idleSince = null;
        if (TrainingPolicy is not null && !candidates.Any(candidate => candidate.Action == decision.Actions.FirstOrDefault()?.Action))
        {
            // The explicit teacher obeys the same live placement constraints as the offline economy host.
            decision = EconomyDecision.Wait;
        }
        if (DecisionOverride is not null)
        {
            int index = Enumerable.Range(0, candidates.Count).FirstOrDefault(i =>
                candidates[i].Action == decision.Actions.FirstOrDefault()?.Action, -1);
            if (index >= 0)
            {
                int next = DecisionOverride(context, candidates, index);
                if (next != index) decision = candidates[next].Decide();
            }
        }
        DecisionObserver?.Invoke(context, candidates, decision);
        ProductionDecisions++;
        if (commands.RemainingBudget > 0 && decision.Actions.Count == 0 && IdleProduction.Any(status => status.Reason == "available-action"))
            FundedIdleDecisions++;
        IReadOnlyList<EconomyActionFeedback> results = _adapter.Execute(world, commands, context, decision);
        if (TrainingPolicy is null)
            foreach (var intent in decision.Actions)
                if (results.Any(result => result.IntentId == intent.Id && result.Status == EconomyActionStatus.Accepted)) Learning.Track(context, intent);
        AcceptedActions += results.Count(feedback => feedback.Status == EconomyActionStatus.Accepted);
        WaitingForPlacementActions += results.Count(feedback => feedback.Status == EconomyActionStatus.WaitingForPlacement);

        EconomyAction? action = decision.Actions.FirstOrDefault()?.Action;
        if (action is not null && results.Any(result => result.Status == EconomyActionStatus.Accepted) &&
            _definitions.Products.GetValueOrDefault(action.ProductId)?.DeploymentTarget == _definitions.Roles[BuildOrderRoles.OilExtractor])
            ExpansionCommitted?.Invoke(world.CurrentTick);
        world.Decisions.Record(Name, TrainingPolicy is null ? "NeuralDecision" : "TrainingTeacherDecision",
            decision.Actions.Count == 0 ? "wait" : TrainingPolicy is null ? "highest neural action score" : "explicit offline teacher",
            values: new Dictionary<string, object?>
            {
                ["action"] = action?.Kind.ToString() ?? "Wait",
                ["productId"] = action?.ProductId,
                ["candidates"] = candidates.Count,
                ["spendableResources"] = context.SpendableResources,
                ["status"] = results.FirstOrDefault()?.Status.ToString(),
                ["idleProducers"] = IdleProduction,
            });
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        entries.Add(new(Name, "Economy", new Dictionary<string, object?>
        {
            ["parameters"] = ParameterCount,
            ["acceptedActions"] = AcceptedActions,
            ["waitingForPlacementActions"] = WaitingForPlacementActions,
            ["rejectedActions"] = RejectedActions,
            ["pendingSites"] = Placement.PendingSiteCount,
            ["spendableResources"] = LastContext?.SpendableResources,
            ["fundedIdleDecisions"] = FundedIdleDecisions,
            ["productionDecisions"] = ProductionDecisions,
            ["learnedInvestments"] = Learning.Experience.Outcomes,
            ["ambiguousInvestments"] = Learning.CancelledTrials,
        }));
    }
}
