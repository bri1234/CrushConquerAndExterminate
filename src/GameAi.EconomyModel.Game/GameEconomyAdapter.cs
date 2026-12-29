using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.EconomyModel.Game;

/// <summary>Connects any bot's shared economy policy to real player observations and budgeted game commands.</summary>
/// <remarks>
/// One adapter belongs to one player. Its caller owns demand, expansion permissions and exclusive spending
/// authority. Call Capture once per decision, then execute at most one decision through the same world view.
/// No live query or command sink is retained after that call. Prototype production requires a saved design.
/// </remarks>
public sealed partial class GameEconomyAdapter
{
    private readonly EconomyDefinitions _definitions;
    private readonly int _playerId;
    private readonly IGameEconomyBuildingPlacement? _placement;
    private readonly GameEconomyObservation _observations = new();
    private readonly Dictionary<Guid, Pending> _pending = [];
    private readonly Dictionary<Guid, EconomyActionFeedback> _feedback = [];
    private readonly Dictionary<Guid, EconomyActionIntent> _submitted = [];
    private int _lastSubmissionTick = -1;

    /// <summary>Exposes episode-local identity mapping to callers publishing instance-specific upgrade goals.</summary>
    public GameEconomyObservation Observations => _observations;

    /// <summary>Creates isolated execution state for the supplied immutable faction catalog.</summary>
    public GameEconomyAdapter(int playerId, EconomyDefinitions definitions,
        IGameEconomyBuildingPlacement? placement = null)
    {
        _playerId = playerId;
        _definitions = definitions;
        _placement = placement;
    }

    /// <summary>Reconciles earlier submissions and creates a detached context containing all pending reservations.</summary>
    public EconomyDecisionContext Capture(AiWorldView world, EconomyDemand demand, EconomyConstraints constraints,
        int decisionIntervalTicks)
    {
        CheckPlayer(world);
        var observation = _observations.Capture(world, _definitions);
        Reconcile(world);
        long externalCosts = world.OwnOrders.Where(order => order.Kind == ProductionOrderKind.Product &&
            GameEconomyObservation.Product(_definitions, order.DefinitionId, order.PrototypeConfigurationWord) is null)
            .Sum(order => order.RemainingCost + Math.Max(0, order.RemainingCount - 1L) * order.TotalCost);
        if (externalCosts > 0)
        {
            // Unknown prototype queues still compete for money, even when this policy never produces those designs.
            constraints = new(checked(constraints.ResourceReserve + externalCosts), constraints.AllowedExpansionSourceIds);
        }
        var context = new EconomyDecisionContext(observation, _definitions,
            new(world.MaximumTechnologyLevel, decisionIntervalTicks, 1), demand, constraints,
            _pending.Values.Select(pending => new EconomyPendingAction(pending.Intent, pending.Cost)), _feedback.Values);
        _feedback.Clear();
        return context;
    }

    /// <summary>Retains waiting and removes actions blocked by current placement, technology, designs or reachability.</summary>
    public IReadOnlyList<EconomyActionCandidate> Candidates(AiWorldView world, EconomyDecisionContext context, bool legacy = false) =>
        EconomyActionCandidates.Create(context, legacy).Where(candidate => candidate.Action is null ||
            Plan(world, context, candidate.Action) is not null).ToArray();

    /// <summary>Validates the host contract and records accepted, pending or rejected work without repeating intent IDs.</summary>
    public IReadOnlyList<EconomyActionFeedback> Execute(AiWorldView world, AiCommandIssuer commands,
        EconomyDecisionContext context, EconomyDecision decision)
    {
        CheckPlayer(world);
        if (commands.PlayerId != _playerId || context.Observation.Tick != world.CurrentTick ||
            !ReferenceEquals(context.Definitions, _definitions))
        {
            throw new ArgumentException("Context and command sink must belong to this player's current decision.");
        }
        context.ValidateDecision(decision);
        ContinueDeployments(world, commands);
        var results = new List<EconomyActionFeedback>();
        foreach (var intent in decision.Actions)
        {
            if (intent.Action.Kind == EconomyActionKind.Wait)
            {
                Record(new(intent.Id, EconomyActionStatus.Accepted));
                continue;
            }
            if (_submitted.TryGetValue(intent.Id, out var previous))
            {
                if (previous != intent)
                {
                    throw new ArgumentException("A submitted intent cannot change its payload.", nameof(decision));
                }
                results.Add(new(intent.Id, EconomyActionStatus.Accepted, "Intent already submitted; no command repeated."));
                continue;
            }
            if (_lastSubmissionTick == world.CurrentTick)
            {
                Record(new(intent.Id, EconomyActionStatus.Rejected, "Only one new economic intent is permitted per decision tick."));
                continue;
            }
            var plan = Plan(world, context, intent.Action);
            if (plan is null || !context.CanCommit(plan.Cost))
            {
                Record(new(intent.Id, EconomyActionStatus.Rejected, "Live feasibility or spending constraint failed."));
                continue;
            }
            if (intent.Action.Kind == EconomyActionKind.Produce && plan.Position is FixedVector2 position &&
                _placement is not null && !_placement.Prepare(world, commands,
                    _definitions.Products[intent.Action.ProductId].GameDefinitionId, position))
            {
                Record(new(intent.Id, EconomyActionStatus.WaitingForPlacement, "Own units are clearing the selected building site."));
                continue;
            }
            AiCommandResult result = Submit(commands, intent.Action, plan);
            if (!result.Accepted)
            {
                Record(new(intent.Id, EconomyActionStatus.Rejected, result.Status.ToString()));
                continue;
            }
            _submitted.Add(intent.Id, intent);
            _lastSubmissionTick = world.CurrentTick;
            if (intent.Action.Kind != EconomyActionKind.Wait)
            {
                _pending.Add(intent.Id, new(intent, plan.Cost, world.CurrentTick, plan.Entity,
                    ProductionSnapshot(world, intent.Action), Level(world, intent.Action.TargetId),
                    intent.Action.Kind == EconomyActionKind.Deploy ? new(world.CurrentTick) : null));
            }
            Record(new(intent.Id, EconomyActionStatus.Accepted));
        }
        return results.AsReadOnly();

        /// <summary>Keeps the latest feedback for the following decision as well as immediate diagnostics.</summary>
        void Record(EconomyActionFeedback feedback)
        {
            results.Add(feedback);
            _feedback[feedback.IntentId] = feedback;
        }
    }

    /// <summary>Constructs a command plan exclusively from current permitted observations and game-rule queries.</summary>
    private ExecutionPlan? Plan(AiWorldView world, EconomyDecisionContext context, EconomyAction action)
    {
        CheckPlayer(world);
        Guid producer = _observations.EntityId(action.ProducerId);
        Guid target = _observations.EntityId(action.TargetId);
        switch (action.Kind)
        {
            case EconomyActionKind.Wait:
                return new(Guid.Empty, 0);
            case EconomyActionKind.Produce:
                var product = _definitions.Products[action.ProductId];
                long cost = (long)product.Cost * action.Quantity;
                if (!context.CanCommit(cost))
                {
                    return null;
                }
                if (product.DesignWord != 0)
                {
                    var design = world.OwnPrototypeDesigns.FirstOrDefault(design => design.FactoryEntityId == producer &&
                        design.Configuration.ToConfigurationWord() == product.DesignWord);
                    return design is null ? null : new(producer, cost, Slot: design.SlotIndex);
                }
                if (!world.CanStart(product.GameDefinitionId, producer))
                {
                    return null;
                }
                if (product.IsBuilding)
                {
                    var origin = world.OwnStructureObservations.FirstOrDefault(building => building.Id == producer);
                    if (origin is null || action.Quantity != 1)
                    {
                        return null;
                    }
                    var position = _placement is null
                        ? AiBuildingPlacement.FindFreePosition(world.Spatial, product.GameDefinitionId, origin.Position)
                        : _placement.FindPosition(world, product.GameDefinitionId, producer);
                    return position is null ||
                        world.Spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(product.GameDefinitionId, position.Value) !=
                        AiBuildingPlacementStatus.CanPlace ? null : new(producer, cost, position);
                }
                return new(producer, cost);
            case EconomyActionKind.Upgrade:
            case EconomyActionKind.ResumeUpgrade:
                var research = action.Kind == EconomyActionKind.Upgrade
                    ? world.OwnStructureObservations.FirstOrDefault(building => building.Id == producer)
                    : world.OwnStructureObservations.Where(building => building.State == GameCoreLib.Enums.StructureState.Operational &&
                        _definitions.Products.TryGetValue(building.DefinitionId, out var definition) && definition.IsResearch)
                        .OrderBy(building => _definitions.Upgrades[building.UpgradeLevel].Cost).FirstOrDefault();
                if (research is null || !world.EvaluateUpgrade(research.Id, target).CanStart)
                {
                    return null;
                }
                long upgradeCost = action.Kind == EconomyActionKind.ResumeUpgrade ? 0 : _definitions.Upgrades[research.UpgradeLevel].Cost;
                return context.CanCommit(upgradeCost) ? new(research.Id, upgradeCost) : null;
            case EconomyActionKind.PauseUpgrade:
                var order = world.OwnOrders.FirstOrDefault(order => order.Kind == ProductionOrderKind.BuildingUpgrade &&
                    order.TargetEntityId == target && !order.IsPaused);
                return order is null ? null : new(order.Id, 0);
            case EconomyActionKind.Deploy:
                var deployProduct = _definitions.Products[action.ProductId];
                foreach (var unit in world.OwnUnitObservations.Where(unit => unit.DefinitionId == deployProduct.GameDefinitionId &&
                    !unit.IsLeavingProducer && unit.PendingActionKind is null && !_pending.Values.Any(pending => pending.Entity == unit.Id)))
                {
                    if (action.SourceId == 0)
                    {
                        if (world.Spatial.EvaluateDeploymentSite(unit.Id, unit.Position) == AiBuildingPlacementStatus.CanPlace)
                        {
                            return new(unit.Id, 0);
                        }
                        continue;
                    }
                    var source = world.VisibleOilPatchObservations.FirstOrDefault(source => source.Id == _observations.EntityId(action.SourceId));
                    if (source is null || source.IsOccupied || source.IsBurning || source.OilContent == 0 ||
                        !context.Constraints.AllowedExpansionSourceIds.Contains(action.SourceId) ||
                        world.Spatial.EvaluateDeploymentSite(unit.Id,
                            GameEconomyGeometry.BuildingAnchor(deployProduct.DeploymentTarget, source.Position)) != AiBuildingPlacementStatus.CanPlace)
                    {
                        continue;
                    }
                    var route = world.Spatial.FindPathCost(unit.DefinitionId, AiGeometry.GetCell(unit.Position),
                        AiGeometry.GetCell(source.Position));
                    if (route.Status == AiSpatialQueryStatus.Reachable || CanLeaveOwnStructure(world, unit, source.Position))
                    {
                        return new(unit.Id, 0);
                    }
                }
                return null;
            default:
                return null;
        }
    }

    /// <summary>Allows the game's escape handling when a starting vehicle overlaps its own headquarters footprint.</summary>
    private static bool CanLeaveOwnStructure(AiWorldView world, AiMobileObservation unit, FixedVector2 destination)
    {
        var start = AiGeometry.GetCell(unit.Position);
        var footprint = AiGeometry.GetFootprintBounds(start, UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles);
        bool overlaps = world.OwnStructureObservations.Any(building =>
        {
            var anchor = AiGeometry.GetTile(building.Position);
            return BuildingDefinitionCatalog.Get(building.DefinitionId).Footprint.GetOccupiedTileBounds(anchor.X, anchor.Y).Intersects(footprint);
        });
        if (!overlaps)
        {
            return false;
        }
        var target = AiGeometry.GetCell(destination);
        for (int y = -2; y <= 2; y++)
        {
            for (int x = -2; x <= 2; x++)
            {
                var escape = new Microsoft.Xna.Framework.Point(start.X + x, start.Y + y);
                if (world.Spatial.FindPathCost(unit.DefinitionId, escape, target).Status == AiSpatialQueryStatus.Reachable)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Submits one economic command; actual costs, movement and completions remain authoritative game behavior.</summary>
    private AiCommandResult Submit(AiCommandIssuer commands, EconomyAction action, ExecutionPlan plan) => action.Kind switch
    {
        EconomyActionKind.Produce when plan.Slot is int slot => commands.StartPrototypeProduct(plan.Entity, slot, action.Quantity),
        EconomyActionKind.Produce when plan.Position is FixedVector2 position => commands.Build(plan.Entity,
            _definitions.Products[action.ProductId].GameDefinitionId, position),
        EconomyActionKind.Produce => commands.Produce(plan.Entity, _definitions.Products[action.ProductId].GameDefinitionId, action.Quantity),
        EconomyActionKind.Upgrade or EconomyActionKind.ResumeUpgrade => commands.StartUpgrade(plan.Entity, _observations.EntityId(action.TargetId)),
        EconomyActionKind.PauseUpgrade => commands.PauseUpgrade(plan.Entity),
        EconomyActionKind.Deploy when action.SourceId != 0 => commands.DeployOilExtractor(plan.Entity, _observations.EntityId(action.SourceId)),
        EconomyActionKind.Deploy => commands.DeployHeadquarters(plan.Entity),
        _ => throw new InvalidOperationException("Waiting must use an empty decision."),
    };

    /// <summary>Releases reservations once their effects enter observations, including merged queues and completed copies.</summary>
    private void Reconcile(AiWorldView world)
    {
        foreach (var pending in _pending.Values.ToArray())
        {
            if (world.CurrentTick <= pending.Tick)
            {
                continue;
            }
            var action = pending.Intent.Action;
            bool observed = action.Kind switch
            {
                EconomyActionKind.Produce => ProductionObserved(world, pending),
                EconomyActionKind.Upgrade => Level(world, action.TargetId) > pending.Level || world.OwnOrders.Any(order =>
                    order.Kind == ProductionOrderKind.BuildingUpgrade && order.TargetEntityId == _observations.EntityId(action.TargetId)),
                EconomyActionKind.ResumeUpgrade => Level(world, action.TargetId) > pending.Level || world.OwnOrders.Any(order =>
                    order.TargetEntityId == _observations.EntityId(action.TargetId) && !order.IsPaused),
                EconomyActionKind.PauseUpgrade => world.OwnOrders.Any(order => order.Id == pending.Entity && order.IsPaused),
                EconomyActionKind.Deploy => DeploymentObserved(world, pending, operationalOnly: true),
                _ => true,
            };
            if (observed)
            {
                _pending.Remove(pending.Intent.Id);
                continue;
            }
            if (pending.Deployment is { } deployment && deployment.Observe(world, pending.Entity,
                action.SourceId == 0 ? null : _observations.EntityId(action.SourceId),
                DeploymentObserved(world, pending, operationalOnly: false)))
            {
                continue;
            }
            _pending.Remove(pending.Intent.Id);
            _feedback[pending.Intent.Id] = new(pending.Intent.Id, EconomyActionStatus.Rejected,
                $"{action.Kind} at tick {pending.Tick}: {pending.Deployment?.Failure ?? "submitted production/upgrade effect was not observed"}.");
        }
    }

    /// <summary>Retries only the originally selected deployment after an observed cancellation or movement stall.</summary>
    private void ContinueDeployments(AiWorldView world, AiCommandIssuer commands)
    {
        foreach (var pending in _pending.Values.Where(pending => pending.Deployment?.NeedsRetry == true).ToArray())
        {
            if (commands.RemainingBudget == 0)
            {
                break;
            }
            var action = pending.Intent.Action;
            var source = world.VisibleOilPatchObservations.FirstOrDefault(source => source.Id == _observations.EntityId(action.SourceId));
            if (action.SourceId != 0 && (source is null || source.IsOccupied || source.IsBurning || source.OilContent == 0))
            {
                continue;
            }
            _placement?.ClearDeploymentBlockers(world, commands, pending.Entity);
            if (commands.RemainingBudget == 0)
            {
                continue;
            }
            var result = pending.Deployment!.Retry(world, commands, pending.Entity, source);
            world.Decisions.Record(nameof(GameEconomyAdapter), "RetryDeployment", pending.Deployment!.RetryReason,
                pending.Entity, source?.Id, new Dictionary<string, object?>
                {
                    ["intentId"] = pending.Intent.Id, ["accepted"] = result.Accepted,
                    ["attempt"] = pending.Deployment.Attempts,
                });
            if (!result.Accepted)
            {
                _pending.Remove(pending.Intent.Id);
                _feedback[pending.Intent.Id] = new(pending.Intent.Id, EconomyActionStatus.Rejected,
                    $"Deployment retry at tick {world.CurrentTick} was rejected: {result.Status}.");
            }
        }
    }

    /// <summary>Recognizes an actual deployed structure; movement towards its source is still pending work.</summary>
    private bool DeploymentObserved(AiWorldView world, Pending pending, bool operationalOnly)
    {
        var action = pending.Intent.Action;
        int definition = _definitions.Products[action.ProductId].DeploymentTarget;
        var source = world.VisibleOilPatchObservations.FirstOrDefault(source => source.Id == _observations.EntityId(action.SourceId));
        return world.OwnStructureObservations.Any(building => building.DefinitionId == definition &&
            (!operationalOnly || building.State == GameCoreLib.Enums.StructureState.Operational) &&
            (action.SourceId == 0 ? building.Id == pending.Entity : source is not null && GameEconomyGeometry.SameTile(building.Position, source.Position)));
    }

    /// <summary>Captures existing identities separately from queues so unrelated casualties cannot hide accepted production.</summary>
    private ProductionAdmission ProductionSnapshot(AiWorldView world, EconomyAction action)
    {
        if (action.Kind != EconomyActionKind.Produce)
        {
            return new([], 0);
        }
        var product = _definitions.Products[action.ProductId];
        HashSet<Guid> existing = product.IsBuilding
            ? world.OwnStructureObservations.Where(building => building.DefinitionId == product.GameDefinitionId).Select(building => building.Id).ToHashSet()
            : world.OwnUnitObservations.Where(unit => unit.DefinitionId == product.GameDefinitionId && unit.PrototypeConfigurationWord == product.DesignWord)
                .Select(unit => unit.Id).ToHashSet();
        int queues = world.OwnOrders.Where(order => order.Kind == ProductionOrderKind.Product &&
            order.DefinitionId == product.GameDefinitionId && order.PrototypeConfigurationWord == product.DesignWord &&
            (!product.IsBuilding || order.TargetEntityId is null || !world.OwnStructureObservations.Any(building => building.Id == order.TargetEntityId)))
            .Sum(order => order.RemainingCount);
        return new(existing, queues);
    }

    /// <summary>Recognizes added queues or new instances without counting a preexisting unit's death against submission.</summary>
    private bool ProductionObserved(AiWorldView world, Pending pending)
    {
        var current = ProductionSnapshot(world, pending.Intent.Action);
        return current.QueuedCopies + current.ExistingIds.Count(id => !pending.Production.ExistingIds.Contains(id)) >=
            pending.Production.QueuedCopies + pending.Intent.Action.Quantity;
    }

    /// <summary>Reads the current target level, returning minus one after its disappearance.</summary>
    private int Level(AiWorldView world, int target) =>
        world.OwnStructureObservations.FirstOrDefault(building => building.Id == _observations.EntityId(target))?.UpgradeLevel ?? -1;

    /// <summary>Prevents cross-player access and command execution.</summary>
    private void CheckPlayer(AiWorldView world)
    {
        if (world.PlayerId != _playerId)
        {
            throw new ArgumentException("World view belongs to a different player.", nameof(world));
        }
    }

    /// <summary>A transient plan containing identifiers and a detached position, never live queries.</summary>
    private sealed record ExecutionPlan(Guid Entity, long Cost, FixedVector2? Position = null, int? Slot = null);

    /// <summary>Unobserved work and its admission snapshot, isolated per player.</summary>
    private sealed record Pending(EconomyActionIntent Intent, long Cost, int Tick, Guid Entity,
        ProductionAdmission Production, int Level, GameEconomyPendingDeployment? Deployment);

    /// <summary>Separates observed live instances from copies still owed by production.</summary>
    private sealed record ProductionAdmission(HashSet<Guid> ExistingIds, int QueuedCopies);
}
