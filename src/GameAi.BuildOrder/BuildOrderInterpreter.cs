namespace GameAi.BuildOrder;

/// <summary>
/// Executes a normalized build order against observed state. One instance belongs to one match or
/// evaluation, because it records when each step started and completed.
/// </summary>
/// <remarks>
/// At every decision the list is scanned from the top and every step's state is derived from the
/// observation. A pending step is started only when all earlier steps are started (no overtaking),
/// all steps before the last preceding <c>Wait</c> are completed, a producer has a free slot, no other
/// upgrade runs for an upgrade step, and the funding rule allows it.
/// </remarks>
public sealed class BuildOrderInterpreter
{
    private const string NoFreeSource = "No free oil source.";

    private readonly BuildOrderStrategy _strategy;
    private readonly BuildOrderCatalog _catalog;
    private readonly int?[] _started, _completed;
    private readonly string?[] _skipped;
    // Target count of every step; it depends only on the step list, so it is computed once.
    private readonly int[] _targets;
    // Reused by every decision to avoid allocations; cleared at the start of each decision.
    private readonly ObservedState _state;
    private readonly Dictionary<int, int> _extractorTargets = [];
    private readonly List<int> _extractorOrder = [];

    /// <summary>Creates an interpreter for a normalized build order.</summary>
    public BuildOrderInterpreter(BuildOrderStrategy normalized, BuildOrderCatalog catalog)
    {
        _strategy = normalized;
        _catalog = catalog;
        _state = new(catalog);
        _started = new int?[normalized.Steps.Count];
        _completed = new int?[normalized.Steps.Count];
        _skipped = new string?[normalized.Steps.Count];
        _targets = Targets(normalized.Steps);
    }

    /// <summary>
    /// Gives every step its target: the explicit target, or one more than the highest target listed
    /// before it for the same definition, counted separately for upgrades and other steps.
    /// </summary>
    private static int[] Targets(IReadOnlyList<BuildStep> steps)
    {
        var targets = new int[steps.Count];
        var occurrences = new Dictionary<(bool Upgrade, int Id), int>();
        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (!step.IsStep)
            {
                continue;
            }

            var key = (step.Kind == BuildStepKind.Upgrade, step.Value);
            int k = step.TargetCount > 0 ? step.TargetCount : occurrences.GetValueOrDefault(key) + 1;
            occurrences[key] = Math.Max(occurrences.GetValueOrDefault(key), k);
            targets[i] = k;
        }

        return targets;
    }

    /// <summary>Gets the first decision tick at which each step was observed started and completed.</summary>
    public IReadOnlyList<BuildStepProgress> Progress => _strategy.Steps.Select((step, i) => (step, i)).Where(p => p.step.IsStep)
        .Select(p => new BuildStepProgress(p.i, p.step, _started[p.i], _completed[p.i], _skipped[p.i])).ToArray();

    /// <summary>Returns the commands for one decision.</summary>
    public IReadOnlyList<BuildOrderAction> Decide(BuildOrderObservation observation)
    {
        var state = _state;
        state.Reset(observation);
        var actions = new List<BuildOrderAction>();
        var extractorTargets = _extractorTargets;
        extractorTargets.Clear();
        int credit = _strategy.Credit, limit = _strategy.MaxOrdersPerProducer;
        bool completedSoFar = true, barrierOpen = true, issuing = true;
        for (int i = 0; i < _strategy.Steps.Count; i++)
        {
            var step = _strategy.Steps[i];
            switch (step.Kind)
            {
                case BuildStepKind.Wait:
                    barrierOpen = completedSoFar;
                    continue;
                case BuildStepKind.Credit:
                    credit = step.Value;
                    continue;
                case BuildStepKind.Limit:
                    limit = step.Value;
                    continue;
            }
            int k = _targets[i];
            bool canReach = issuing && barrierOpen;
            // The state changes only when a command is issued, so the started state is computed once
            // and again only after a successful start.
            bool skipped = _skipped[i] is not null;
            bool started = skipped || state.Started(step, k);
            if (issuing && !started)
            {
                if (barrierOpen)
                {
                    // An absolute count may require several commands in this decision, just like
                    // consecutive single-occurrence steps in the compact format.
                    while (!started && TryStart(i, step, k, state, credit, limit, actions))
                    {
                        skipped = _skipped[i] is not null;
                        started = skipped || state.Started(step, k);
                    }
                }
                issuing = barrierOpen && started;
            }
            bool completed = skipped || state.Completed(step, k);
            if (!skipped && started)
            {
                _started[i] ??= observation.Tick;
            }

            if (!skipped && completed)
            {
                _completed[i] ??= observation.Tick;
            }

            if (!skipped && (started || canReach) && step.Kind == BuildStepKind.Extractor)
            {
                extractorTargets[step.Value] = k;
            }

            issuing &= started;
            completedSoFar &= completed;
        }
        Deploy(state, extractorTargets, actions);
        if (issuing)
        {
            Sustain(state, credit, limit, actions);
        }

        return actions;
    }

    /// <summary>Issues the command of a pending step, or skips it; returns whether the step no longer blocks.</summary>
    private bool TryStart(int index, BuildStep step, int target, ObservedState state, int credit, int limit, List<BuildOrderAction> actions)
    {
        var product = _catalog.Products[step.Value];
        switch (step.Kind)
        {
            case BuildStepKind.Upgrade:
                return TryUpgrade(product, target, state, credit, actions);
            case BuildStepKind.Extractor:
                var vehicle = _catalog.DeploymentVehicle(product.Id)!;
                if (state.FreeSources <= state.VehiclesUnderway(product.Id))
                {
                    _skipped[index] = NoFreeSource;
                    return true;
                }
                return TryProduce(vehicle, state, credit, limit, actions);
            default:
                return TryProduce(product, state, credit, limit, actions);
        }
    }

    /// <summary>Orders one copy at the eligible producer with a free slot and the fewest queued copies.</summary>
    private bool TryProduce(BuildOrderProduct product, ObservedState state, int credit, int limit, List<BuildOrderAction> actions)
    {
        if (product.RequiredWeaponsDefinitionId != 0 && state.Level(product.RequiredWeaponsDefinitionId) < product.RequiredWeaponsLevel)
        {
            return false;
        }
        // The buildings are in identifier order, so the first of equally queued producers has the lowest identifier.
        BuildOrderBuilding? producer = null;
        for (int i = 0; i < state.Buildings.Count; i++)
        {
            var b = state.Buildings[i];
            if (b.DefinitionId != product.ProducerId || b.Level < product.RequiredLevel ||
                !(!product.IsBuilding && state.HasUnitOrder(b.Id, product.Id) || state.Orders(b.Id) < limit))
            {
                continue;
            }

            if (producer is null || state.Queued(b.Id) < state.Queued(producer.Id))
            {
                producer = b;
            }
        }
        if (producer is null || !state.Affordable(product.Cost, credit))
        {
            return false;
        }

        state.AddOrder(producer.Id, product);
        actions.Add(new(BuildOrderActionKind.Produce, product.Id, producer.Id));
        return true;
    }

    /// <summary>
    /// Upgrades the highest building of a definition below a level, counting running upgrades and taking
    /// the lowest identifier among equal levels, so that one building after the other reaches the level.
    /// </summary>
    private bool TryUpgrade(BuildOrderProduct product, int level, ObservedState state, int credit, List<BuildOrderAction> actions)
    {
        // The buildings are in identifier order, so the first of equally high targets has the lowest identifier.
        BuildOrderBuilding? target = null, research = null;
        int targetIndex = -1;
        for (int i = 0; i < state.Buildings.Count; i++)
        {
            var b = state.Buildings[i];
            if (b.DefinitionId == product.Id && state.EffectiveBuildingLevel(i) < level &&
                (target is null || state.EffectiveBuildingLevel(i) > state.EffectiveBuildingLevel(targetIndex)))
            {
                target = b;
                targetIndex = i;
            }

            if (research is null && _catalog.Products[b.DefinitionId].IsResearch)
            {
                research = b;
            }
        }
        if (target is null || research is null || state.UpgradeRunning)
        {
            return false;
        }

        int cost = _catalog.UpgradeCosts[Math.Min(research.Level, _catalog.UpgradeCosts.Count - 1)];
        if (!state.Affordable(cost, credit))
        {
            return false;
        }

        state.AddUpgrade(targetIndex, cost);
        actions.Add(new(BuildOrderActionKind.Upgrade, ProducerId: research.Id, TargetId: target.Id));
        return true;
    }

    /// <summary>Deploys available extractor vehicles until the started extractor steps are covered.</summary>
    private void Deploy(ObservedState state, Dictionary<int, int> targets, List<BuildOrderAction> actions)
    {
        _extractorOrder.Clear();
        _extractorOrder.AddRange(targets.Keys);
        _extractorOrder.Sort();
        foreach (int extractorId in _extractorOrder)
        {
            int target = targets[extractorId];
            var vehicle = _catalog.DeploymentVehicle(extractorId)!;
            while (state.Extractors(extractorId) < target && state.Available(vehicle.Id) > 0 && state.FreeSources > 0)
            {
                actions.Add(new(BuildOrderActionKind.Deploy, vehicle.Id, SourceId: state.DeployOn(extractorId, vehicle.Id).Id));
            }
        }
    }

    /// <summary>Keeps one order per sustained unit at every eligible producer; stops at the first unaffordable copy.</summary>
    private void Sustain(ObservedState state, int credit, int limit, List<BuildOrderAction> actions)
    {
        foreach (int unit in _strategy.Sustain)
        {
            var product = _catalog.Products[unit];
            if (product.RequiredWeaponsDefinitionId != 0 && state.Level(product.RequiredWeaponsDefinitionId) < product.RequiredWeaponsLevel)
            {
                continue;
            }

            for (int i = 0; i < state.Buildings.Count; i++)
            {
                var producer = state.Buildings[i];
                if (producer.DefinitionId != product.ProducerId || producer.Level < product.RequiredLevel)
                {
                    continue;
                }

                if (state.HasUnitOrder(producer.Id, unit) || state.Orders(producer.Id) >= limit)
                {
                    continue;
                }

                if (!state.Affordable(product.Cost, credit))
                {
                    return;
                }

                state.AddOrder(producer.Id, product);
                actions.Add(new(BuildOrderActionKind.Produce, unit, producer.Id));
            }
        }
    }
}
