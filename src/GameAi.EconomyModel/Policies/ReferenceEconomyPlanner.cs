namespace GameAi.EconomyModel;

/// <summary>Resolves one baseline action and its prerequisites without retaining state between decisions.</summary>
internal sealed class ReferenceEconomyPlanner(EconomyDecisionContext context, int? preferredSourceId = null)
{
    private readonly EconomyObservation _state = context.Observation;
    private readonly EconomyDefinitions _definitions = context.Definitions;
    private bool _waitingForResources;

    /// <summary>Gets whether normal production should leave funds for the next oil investment.</summary>
    public bool SavingForOil { get; private set; }

    /// <summary>Serves one desired total, including resuming a paused upgrade that already covers its goal.</summary>
    public EconomyAction? Serve(EconomyGoal goal)
    {
        var progress = context.GetProgress(goal.Id);
        if (!progress.IsAvailable || progress.IsComplete)
        {
            return null;
        }

        return goal switch
        {
            EconomyUpgradeGoal upgrade => Upgrade(_state.Buildings.Single(b => b.Id == upgrade.BuildingId), upgrade.Level, []),
            EconomyUnitGoal unit when progress.Uncovered > 0 => EnsureCount(unit.ProductId, unit.Count, []),
            EconomyBuildingGoal building when progress.Uncovered > 0 => EnsureCount(building.ProductId, building.Count, []),
            _ => null,
        };
    }

    /// <summary>Bootstraps a bounded number of nearby permitted sources and maintains a small shared fleet.</summary>
    public EconomyAction? InvestInOil(ReferenceEconomyPolicyOptions options)
    {
        _waitingForResources = false;
        var action = PlanOil(options);
        SavingForOil = _waitingForResources;
        return action;
    }

    /// <summary>Finds an oil investment and records when its next commitment needs more savings.</summary>
    private EconomyAction? PlanOil(ReferenceEconomyPolicyOptions options)
    {
        if (options.TankersPerSource == 0)
        {
            return null;
        }

        var station = Station();
        var extractor = ProductForRole("OilExtractor", product => product.IsExtractor);
        var tanker = ProductForRole("Tanker", product => product.IsTanker);
        if (station is null || tanker is null)
        {
            return null;
        }

        int routes = _state.Sources.Count(source => source.Oil > 0 &&
            (source.ExtractorId != 0 || source.Deploying || SourcePending(source.Id)));
        var freeSource = FreeSource();
        bool expand = routes < options.MaximumActiveSources && freeSource is not null && extractor is not null &&
            Coverage(extractor.Id) < extractor.MaximumCount;
        if (routes == 0 && !expand)
        {
            return null;
        }

        if (Coverage(station.Id) == 0)
        {
            return EnsureCount(station.Id, 1, []);
        }

        if (expand && DeployBuilding(extractor!, []) is { } deployment)
        {
            return deployment;
        }

        // A station under construction already contributes its granted tanker to coverage.
        return EnsureCount(tanker.Id, (long)routes * options.TankersPerSource, []);
    }

    /// <summary>Improves conversion only for an operating oil economy, within the configured technology ceiling.</summary>
    public EconomyAction? UpgradeEconomy(ReferenceEconomyPolicyOptions options)
    {
        if (options.TankersPerSource == 0 || !_state.Sources.Any(source => source.Oil > 0 && source.ExtractorId != 0) ||
            !_state.Units.Any(pair => _definitions.Products[pair.Key].IsTanker && pair.Value.Available > 0))
        {
            return null;
        }

        int limit = Math.Min(options.EconomicUpgradeLevel, context.Rules.MaximumTechnologyLevel);
        foreach (var building in _state.Buildings.OrderBy(building => building.Level).ThenBy(building => building.Id))
        {
            var product = _definitions.Products[building.DefinitionId];
            if (product.GrantedUnitId is not null && product.Upgradeable && building.Level < limit &&
                _definitions.Upgrades[building.Level + 1].OilConversionFactor > _definitions.Upgrades[building.Level].OilConversionFactor &&
                Upgrade(building, limit, []) is { } action)
            {
                return action;
            }
        }

        return null;
    }

    /// <summary>Counts accepted and pending work using the same rules as external desired-total goals.</summary>
    private long Coverage(int productId)
    {
        EconomyGoal goal = _definitions.Products[productId].IsBuilding
            ? new EconomyBuildingGoal(Guid.Empty, productId, 0) : new EconomyUnitGoal(Guid.Empty, productId, 0);
        return EconomyGoalProgress.Measure(goal, context).Covered;
    }

    /// <summary>Offers one additional producer when outstanding demand can use parallel production.</summary>
    public EconomyAction? ExpandProduction(EconomyGoal goal, int maximumProducers)
    {
        bool expectedProduction = context.Demand.Capacity.AllowsInvestment && context.Demand.Capacity.DesiredIncomePerSecond > 0;
        if (goal is not EconomyUnitGoal unit || context.GetProgress(goal.Id).Uncovered <= 0 && !expectedProduction ||
            !_definitions.Products.TryGetValue(unit.ProductId, out var product) || product.IsTanker ||
            product.DeploymentTarget != 0 || maximumProducers <= 1 ||
            !_definitions.Products.TryGetValue(product.ProducerId, out var producer) || !producer.IsBuilding)
        {
            return null;
        }

        long producers = Coverage(product.ProducerId);
        return producers > 0 && producers < maximumProducers
            ? EnsureCount(product.ProducerId, producers + 1, []) : null;
    }

    /// <summary>Builds one missing copy or the next missing prerequisite, with a cycle guard for catalog dependencies.</summary>
    private EconomyAction? EnsureCount(int productId, long count, HashSet<int> path)
    {
        if (!_definitions.Products.TryGetValue(productId, out var product) || Coverage(productId) >= count || !path.Add(productId))
        {
            return null;
        }

        try
        {
            if (product.IsBuilding && Coverage(productId) >= product.MaximumCount)
            {
                return null;
            }

            if (product.IsBuilding && _definitions.Products.Values.Any(vehicle => vehicle.DeploymentTarget == productId))
            {
                return DeployBuilding(product, path);
            }

            return Produce(product, path);
        }
        finally
        {
            path.Remove(productId);
        }
    }

    /// <summary>Finds a ready producer or prepares its building, technology and weapons prerequisites.</summary>
    private EconomyAction? Produce(EconomyProduct product, HashSet<int> path)
    {
        if (product.RequiredLevel > context.Rules.MaximumTechnologyLevel ||
            product.RequiredWeaponsLevel > context.Rules.MaximumTechnologyLevel)
        {
            return null;
        }

        if (product.RequiredWeaponsDefinitionId != 0 && !_state.Buildings.Any(building =>
            building.DefinitionId == product.RequiredWeaponsDefinitionId && building.Level >= product.RequiredWeaponsLevel))
        {
            return EnsureLevel(product.RequiredWeaponsDefinitionId, product.RequiredWeaponsLevel, path);
        }

        var producers = _state.Buildings.Where(building => building.DefinitionId == product.ProducerId)
            .OrderByDescending(building => building.Level).ThenBy(building => building.Id).ToArray();
        if (producers.Length == 0)
        {
            return EnsureCount(product.ProducerId, 1, path);
        }

        if (producers[0].Level < product.RequiredLevel)
        {
            return Upgrade(producers[0], product.RequiredLevel, path);
        }

        if (!Affordable(product.Cost))
        {
            return null;
        }

        var producer = producers.Where(building => building.Level >= product.RequiredLevel &&
                (product.IsBuilding || Queued(building.Id, product.Id) < _definitions.MaximumQueueCount))
            .OrderBy(building => Queued(building.Id)).ThenBy(building => building.Id).FirstOrDefault();
        return producer is null ? null : new(EconomyActionKind.Produce, product.Id, producer.Id);
    }

    /// <summary>Counts queued and pending production for producer selection and queue limits.</summary>
    private long Queued(int producerId, int? productId = null) =>
        _state.Orders.Where(order => order.ProducerId == producerId && order.UpgradeTargetId is null &&
            (productId is null || order.ProductId == productId)).Sum(order => (long)order.RemainingCount) +
        context.PendingActions.Where(pending => pending.Intent.Action is { Kind: EconomyActionKind.Produce } action &&
            action.ProducerId == producerId && (productId is null || action.ProductId == productId))
            .Sum(pending => (long)pending.Intent.Action.Quantity);

    /// <summary>Prepares one highest-level instance of a prerequisite definition.</summary>
    private EconomyAction? EnsureLevel(int productId, int level, HashSet<int> path)
    {
        var target = _state.Buildings.Where(building => building.DefinitionId == productId)
            .OrderByDescending(building => building.Level).ThenBy(building => building.Id).FirstOrDefault();
        return target is null ? EnsureCount(productId, 1, path) : Upgrade(target, level, path);
    }

    /// <summary>Resumes a relevant paused upgrade or funds one level using the cheapest available research price.</summary>
    private EconomyAction? Upgrade(EconomyBuilding target, int level, HashSet<int> path)
    {
        var product = _definitions.Products[target.DefinitionId];
        if (!product.Upgradeable || target.Level >= level || level > context.Rules.MaximumTechnologyLevel ||
            _state.Orders.Any(order => order.UpgradeTargetId is not null && !order.Paused) ||
            context.PendingActions.Any(pending => pending.Intent.Action.Kind is EconomyActionKind.Upgrade or EconomyActionKind.ResumeUpgrade))
        {
            return null;
        }

        var existing = _state.Orders.FirstOrDefault(order => order.UpgradeTargetId == target.Id ||
            product.FactionWideLevel && order.UpgradeTargetId is not null && order.ProductId == product.Id);
        if (existing is not null)
        {
            return new(EconomyActionKind.ResumeUpgrade, TargetId: existing.UpgradeTargetId!.Value);
        }

        if (product.FactionWideLevel && _state.Orders.Any(order => order.UpgradeTargetId is not null &&
            _definitions.Products[order.ProductId].FactionWideLevel))
        {
            return null;
        }

        var research = _state.Buildings.Where(building => _definitions.Products[building.DefinitionId].IsResearch)
            .OrderBy(building => _definitions.Upgrades[building.Level].Cost).ThenBy(building => building.Id).FirstOrDefault();
        if (research is null)
        {
            var definition = ProductForRole("ResearchBuilding", candidate => candidate.IsResearch);
            return definition is null ? null : EnsureCount(definition.Id, 1, path);
        }

        return Affordable(_definitions.Upgrades[research.Level].Cost)
            ? new(EconomyActionKind.Upgrade, ProducerId: research.Id, TargetId: target.Id) : null;
    }

    /// <summary>Checks full-cost admission and records budget blockage for the oil investment pass.</summary>
    private bool Affordable(long cost)
    {
        bool affordable = context.CanCommit(cost);
        _waitingForResources |= !affordable;
        return affordable;
    }

    /// <summary>Uses an available vehicle or produces one, reserving sources and vehicles already pending.</summary>
    private EconomyAction? DeployBuilding(EconomyProduct building, HashSet<int> path)
    {
        var vehicle = _definitions.Products.Values.Where(product => product.DeploymentTarget == building.Id)
            .OrderBy(product => product.Cost).ThenBy(product => product.Id).FirstOrDefault();
        var source = building.IsExtractor ? FreeSource() : null;
        if (vehicle is null || building.IsExtractor && source is null || Coverage(building.Id) >= building.MaximumCount)
        {
            return null;
        }

        int reserved = context.PendingActions.Count(pending => pending.Intent.Action.Kind == EconomyActionKind.Deploy &&
            pending.Intent.Action.ProductId == vehicle.Id);
        if (_state.UnitCount(vehicle.Id) > reserved)
        {
            return new(EconomyActionKind.Deploy, vehicle.Id, SourceId: source?.Id ?? 0);
        }

        return EnsureCount(vehicle.Id, 1, path);
    }

    /// <summary>Chooses the nearest permitted nonempty source without observed or pending extraction.</summary>
    private EconomySourceObservation? FreeSource() => _state.Sources.Where(source => source.Oil > 0 &&
        (preferredSourceId is null || source.Id == preferredSourceId) &&
        source.ExtractorId == 0 && !source.Deploying && !SourcePending(source.Id) &&
        context.Constraints.AllowedExpansionSourceIds.Contains(source.Id))
        .OrderBy(source => source.TravelTicks).ThenBy(source => source.Id).FirstOrDefault();

    /// <summary>Checks source reservations held by the execution host.</summary>
    private bool SourcePending(int sourceId) => context.PendingActions.Any(pending =>
        pending.Intent.Action.Kind == EconomyActionKind.Deploy && pending.Intent.Action.SourceId == sourceId);

    /// <summary>Resolves the station role with the same granted-unit recognition used by model transport.</summary>
    private EconomyProduct? Station() => ProductForRole("PowerStation", product => product.IsBuilding &&
        product.GrantedUnitId is int unit && _definitions.Products[unit].IsTanker);

    /// <summary>Uses a compatible role, otherwise the cheapest matching product with a stable identifier tie-break.</summary>
    private EconomyProduct? ProductForRole(string role, Func<EconomyProduct, bool> matches)
    {
        var product = _definitions.Resolve(role);
        return product is not null && matches(product) ? product : _definitions.Products.Values.Where(matches)
            .OrderBy(candidate => candidate.Cost).ThenBy(candidate => candidate.Id).FirstOrDefault();
    }
}
