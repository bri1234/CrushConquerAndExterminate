using System.Collections.ObjectModel;

namespace GameAi.EconomyModel;

/// <summary>Detached inputs shared by learned and rule-based economic decisions.</summary>
/// <remarks>
/// IDs are stable within a player's episode. The host supplies observations containing only permitted
/// knowledge, and removes pending actions once their effects appear in those observations. Catalogs
/// and their pure rule provider may be shared; mutable policy instances belong to individual players.
/// </remarks>
public sealed class EconomyDecisionContext
{
    /// <summary>Gets a snapshot whose collections are copied from the caller.</summary>
    public EconomyObservation Observation { get; }

    /// <summary>Gets the immutable product catalog and pure economic rules.</summary>
    public EconomyDefinitions Definitions { get; }

    /// <summary>Gets runtime limits, without a training scenario or its future events.</summary>
    public EconomyDecisionRules Rules { get; }

    /// <summary>Gets the complete current demand.</summary>
    public EconomyDemand Demand { get; }

    /// <summary>Gets the spending and expansion constraints.</summary>
    public EconomyConstraints Constraints { get; }

    /// <summary>Gets commitments whose effects are not yet included in the observation.</summary>
    public IReadOnlyList<EconomyPendingAction> PendingActions { get; }

    /// <summary>Gets the latest result per attempted intent since the last decision.</summary>
    public IReadOnlyList<EconomyActionFeedback> Feedback { get; }

    /// <summary>Gets unpaid observed production costs plus disjoint pending reservations.</summary>
    public long CommittedResources { get; }

    /// <summary>Gets resources available for new commitments after outstanding costs and the reserve.</summary>
    public long SpendableResources { get; }

    /// <summary>Copies observations and validates demand, constraints, pending identities and feedback.</summary>
    public EconomyDecisionContext(EconomyObservation observation, EconomyDefinitions definitions,
        EconomyDecisionRules rules, EconomyDemand demand, EconomyConstraints constraints,
        IEnumerable<EconomyPendingAction>? pendingActions = null, IEnumerable<EconomyActionFeedback>? feedback = null)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentNullException.ThrowIfNull(constraints);

        Definitions = definitions;
        Rules = rules;
        Demand = demand;
        Constraints = constraints;
        Observation = observation with
        {
            Buildings = Array.AsReadOnly(observation.Buildings.ToArray()),
            Units = new ReadOnlyDictionary<int, EconomyUnitCount>(new Dictionary<int, EconomyUnitCount>(observation.Units)),
            Orders = Array.AsReadOnly(observation.Orders.ToArray()),
            Sources = Array.AsReadOnly(observation.Sources.ToArray()),
        };
        PendingActions = Array.AsReadOnly((pendingActions ?? []).ToArray());
        Feedback = Array.AsReadOnly((feedback ?? []).ToArray());

        ValidateObservation();
        ValidateDemand();
        ValidatePendingAndFeedback();

        long committed = 0;
        foreach (var order in Observation.Orders)
        {
            // RemainingCost describes the current copy, not all copies still queued.
            long laterCopies = order.UpgradeTargetId is null
                ? (long)(order.RemainingCount - 1) * definitions.Products[order.ProductId].Cost : 0;
            committed = checked(committed + order.RemainingCost + laterCopies);
        }

        foreach (var pending in PendingActions)
        {
            committed = checked(committed + pending.ReservedResources);
        }

        CommittedResources = committed;
        long free = Math.Max(0, Observation.Resources - committed);
        SpendableResources = Math.Max(0, free - constraints.ResourceReserve);
    }

    /// <summary>Checks whether a new total commitment fits; zero-cost actions remain possible below reserve.</summary>
    /// <remarks>For a batch, test the combined new cost, not each action independently against the same balance.</remarks>
    public bool CanCommit(long resources)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(resources);
        return resources <= SpendableResources;
    }

    /// <summary>Measures a current goal against completed, queued and unobserved pending work.</summary>
    public EconomyGoalProgress GetProgress(Guid goalId)
    {
        var goal = Demand.Goals.FirstOrDefault(goal => goal.Id == goalId)
            ?? throw new ArgumentException("The goal is not in the current demand.", nameof(goalId));
        return EconomyGoalProgress.Measure(goal, this);
    }

    /// <summary>Checks decision identity, references, command limit and expansion permissions.</summary>
    /// <remarks>
    /// This does not predict placement, execution-time availability or full action costs. The host must
    /// validate those and reserve the combined new spending before submission. Retransmitted pending
    /// intents retain their payload and reservation; they are not new spending.
    /// </remarks>
    public void ValidateDecision(EconomyDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (decision.Actions.Count > Rules.MaximumActions)
        {
            throw new ArgumentException("Decision exceeds the action limit.", nameof(decision));
        }

        foreach (var intent in decision.Actions)
        {
            var pending = PendingActions.FirstOrDefault(pending => pending.Intent.Id == intent.Id);
            if (pending is not null && pending.Intent != intent)
            {
                throw new ArgumentException("A pending intent cannot change its payload.", nameof(decision));
            }

            if (pending is null && intent.GoalId is Guid goalId && !Demand.Goals.Any(goal => goal.Id == goalId))
            {
                throw new ArgumentException("A new intent refers to a withdrawn or unknown goal.", nameof(decision));
            }

            ValidateActionReferences(intent.Action);
            if (intent.Action.Kind == EconomyActionKind.Deploy && intent.Action.SourceId != 0 &&
                !Constraints.AllowedExpansionSourceIds.Contains(intent.Action.SourceId))
            {
                throw new ArgumentException("Deployment to this source is not permitted.", nameof(decision));
            }
        }
    }

    /// <summary>Validates catalog references and the shape of a detached observation.</summary>
    private void ValidateObservation()
    {
        if (Rules.MaximumTechnologyLevel < 0 || Rules.MaximumTechnologyLevel >= Definitions.Upgrades.Count ||
            Rules.DecisionIntervalTicks <= 0 || Rules.MaximumActions < 0 || Observation.Tick < 0 || Observation.Resources < 0)
        {
            throw new ArgumentException("Decision rules and observation counters must be within their valid ranges.");
        }
        var metrics = Observation.Metrics;
        if (metrics is null || metrics.VisibleThreats < 0 || new[]
            {
                metrics.IncomePerSecond, metrics.SpendingPerSecond, metrics.CompletedUnitsPerSecond,
                metrics.BlockedTankerFraction, metrics.LoadedTankerFraction,
            }.Any(value => !double.IsFinite(value) || value < 0) ||
            metrics.BlockedTankerFraction > 1 || metrics.LoadedTankerFraction > 1)
        {
            throw new ArgumentException("Operating metrics must be finite and within their valid ranges.");
        }

        var buildings = new HashSet<int>();
        foreach (var building in Observation.Buildings)
        {
            if (building.Id <= 0 || !buildings.Add(building.Id) ||
                !Definitions.Products.TryGetValue(building.DefinitionId, out var product) || !product.IsBuilding ||
                building.Level < 0 || building.Level > Rules.MaximumTechnologyLevel)
            {
                throw new ArgumentException("Observation contains an invalid building.");
            }
        }

        foreach (var (id, count) in Observation.Units)
        {
            long available = (long)count.Initial + count.Produced + count.Granted - count.Lost - count.Deployed;
            if (!Definitions.Products.TryGetValue(id, out var product) || product.IsBuilding ||
                count.Initial < 0 || count.Produced < 0 || count.Granted < 0 || count.Lost < 0 || count.Deployed < 0 ||
                available < 0 || available > int.MaxValue)
            {
                throw new ArgumentException("Observation contains an invalid unit count.");
            }
        }

        var orders = new HashSet<int>();
        foreach (var order in Observation.Orders)
        {
            if (order.Id <= 0 || !orders.Add(order.Id) || !Definitions.Products.ContainsKey(order.ProductId) ||
                order.RemainingCount <= 0 || order.RemainingCost < 0 ||
                order.UpgradeTargetId is int target && (!buildings.Contains(target) || order.RemainingCount != 1))
            {
                throw new ArgumentException("Observation contains an invalid order.");
            }
        }

        var sources = new HashSet<int>();
        foreach (var source in Observation.Sources)
        {
            if (source.Id <= 0 || !sources.Add(source.Id) || source.Oil < 0 || source.TravelTicks < 0 || source.Tankers < 0)
            {
                throw new ArgumentException("Observation contains an invalid oil source.");
            }
        }

        if (!Constraints.AllowedExpansionSourceIds.All(sources.Contains))
        {
            throw new ArgumentException("Expansion permissions must refer to observed sources.");
        }
    }

    /// <summary>Checks target types against the catalog; a disappeared upgrade target is allowed but unavailable.</summary>
    private void ValidateDemand()
    {
        foreach (var goal in Demand.Goals)
        {
            if (goal is EconomyUpgradeGoal upgrade)
            {
                var building = Observation.Buildings.FirstOrDefault(building => building.Id == upgrade.BuildingId);
                if (upgrade.Level > Rules.MaximumTechnologyLevel ||
                    building is not null && !Definitions.Products[building.DefinitionId].Upgradeable)
                {
                    throw new ArgumentException("Upgrade goal exceeds the technology limit or names a non-upgradeable building.");
                }
            }
            else
            {
                int productId = goal is EconomyUnitGoal unit ? unit.ProductId : ((EconomyBuildingGoal)goal).ProductId;
                if (!Definitions.Products.TryGetValue(productId, out var product) ||
                    product.IsBuilding != (goal is EconomyBuildingGoal))
                {
                    throw new ArgumentException("Goal refers to an unknown product or the wrong product kind.");
                }
            }
        }
    }

    /// <summary>Validates disjoint pending identities and the latest execution result for each intent.</summary>
    private void ValidatePendingAndFeedback()
    {
        var pendingIds = new HashSet<Guid>();
        foreach (var pending in PendingActions)
        {
            EconomyDecision.ValidateIntent(pending.Intent);
            if (pending.ReservedResources < 0 || !pendingIds.Add(pending.Intent.Id))
            {
                throw new ArgumentException("Pending actions require distinct identities and nonnegative reservations.");
            }

            // Targets may have disappeared, but product definitions must remain meaningful.
            if (pending.Intent.Action.Kind is EconomyActionKind.Produce or EconomyActionKind.Deploy &&
                !Definitions.Products.ContainsKey(pending.Intent.Action.ProductId))
            {
                throw new ArgumentException("A pending action refers to an unknown product.");
            }
        }

        var feedbackIds = new HashSet<Guid>();
        foreach (var feedback in Feedback)
        {
            if (feedback.IntentId == Guid.Empty || !feedbackIds.Add(feedback.IntentId) || !Enum.IsDefined(feedback.Status) ||
                feedback.OrderId <= 0 || feedback.Status != EconomyActionStatus.Accepted && string.IsNullOrWhiteSpace(feedback.Reason) ||
                (feedback.Status is EconomyActionStatus.Rejected or EconomyActionStatus.WaitingForPlacement) &&
                    pendingIds.Contains(feedback.IntentId) ||
                feedback.Status == EconomyActionStatus.Deferred && !pendingIds.Contains(feedback.IntentId))
            {
                throw new ArgumentException("Feedback must agree with pending work and describe a valid execution result.");
            }
        }
    }

    /// <summary>Checks IDs required by an action without making a placement or scheduling decision.</summary>
    private void ValidateActionReferences(EconomyAction action)
    {
        bool hasProducer = Observation.Buildings.Any(building => building.Id == action.ProducerId);
        bool hasTarget = Observation.Buildings.Any(building => building.Id == action.TargetId);
        bool valid = action.Kind switch
        {
            EconomyActionKind.Wait => true,
            EconomyActionKind.Produce => hasProducer && Definitions.Products.ContainsKey(action.ProductId) &&
                action.Quantity <= Definitions.MaximumQueueCount,
            EconomyActionKind.Upgrade => hasProducer && hasTarget,
            EconomyActionKind.PauseUpgrade or EconomyActionKind.ResumeUpgrade => hasTarget,
            EconomyActionKind.Deploy => Definitions.Products.TryGetValue(action.ProductId, out var product) &&
                Definitions.Products.TryGetValue(product.DeploymentTarget, out var deployed) && deployed.IsBuilding &&
                (deployed.IsExtractor ? Observation.Sources.Any(source => source.Id == action.SourceId) : action.SourceId == 0),
            _ => false,
        };
        if (!valid)
        {
            throw new ArgumentException("Action refers to unavailable objects or an invalid product.", nameof(action));
        }
    }
}
