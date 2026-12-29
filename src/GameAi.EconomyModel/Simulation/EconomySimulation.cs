namespace GameAi.EconomyModel;

/// <summary>Event-driven economic projection with exact production boundaries and isolated state.</summary>
public sealed class EconomySimulation
{
    private readonly EconomyDefinitions _definitions;
    private readonly EconomyScenario _scenario;
    private readonly IEconomyPolicy? _policy;
    private readonly ScheduledTransport _transport;
    private readonly ScheduledPassiveIncome _passiveIncome = new();
    private readonly List<EconomyBuilding> _buildings = [];
    private readonly Dictionary<int, EconomyUnitCount> _units = [];
    private readonly List<Order> _orders = [];
    private readonly List<EconomySample> _history = [];
    private readonly List<EconomyCommand> _commands = [];
    private readonly List<EconomyCompletion> _completions = [];
    private long _resources, _tankerIncome, _passiveIncomeTotal;
    private long _stalled;
    private int _tick, _nextBuilding, _nextOrder, _events, _skipped;
    private bool _ran;
    // Whether something the policy observes may have changed since its last decision; see IEconomyPolicy.DecidesOnChangesOnly.
    private bool _changed = true;
    private readonly List<(int Tick, int Product, int Order, int SourceId)> _deployments = [];
    private readonly int[] _tankerIds;
    private readonly double _tankerSpeed;
    // Reused per event to avoid allocations; the rates stay valid until an order is added or removed.
    private readonly Dictionary<int, int> _rates = [], _shares = [];
    private bool _ratesValid;
    private readonly List<Order> _orderBuffer = [];
    private readonly HashSet<int> _stalledOrders = [];

    /// <summary>Captures scenario state; tanker transport starts as soon as an extractor and a station are operational.</summary>
    public EconomySimulation(EconomyDefinitions definitions, EconomyScenario scenario, IEconomyPolicy policy)
        : this(definitions, scenario)
    {
        ArgumentNullException.ThrowIfNull(policy);
        _policy = policy;
    }

    /// <summary>Creates isolated state for the step-based training host.</summary>
    internal EconomySimulation(EconomyDefinitions definitions, EconomyScenario scenario)
    {
        scenario.Validate(definitions);
        _definitions = definitions;
        _scenario = scenario with
        {
            Buildings = scenario.Buildings.ToArray(),
            Units = new(scenario.Units),
            Sources = scenario.Sources.ToArray()
        };
        _resources = scenario.InitialResources;
        foreach (var b in scenario.Buildings)
        {
            _buildings.Add(new(++_nextBuilding, b.DefinitionId, b.Level, b.Source));
            _passiveIncome.Add(definitions.Products[b.DefinitionId].PassiveIncome, firstTick: 1);
        }
        foreach (var u in scenario.Units)
        {
            _units.Add(u.Key, new(Initial: u.Value));
        }

        var tankers = definitions.Products.Values.Where(p => p.IsTanker).ToArray();
        _tankerIds = tankers.Select(p => p.Id).ToArray();
        _tankerSpeed = tankers.Select(p => p.MovementSpeed).DefaultIfEmpty().Max();
        _transport = new ScheduledTransport(definitions, _scenario.Sources);
        SynchronizeTransport();
        Observe();
    }

    /// <summary>Runs to the scenario's time limit, jumping across intervals proven free of production or resource boundaries.</summary>
    public EconomyResult Run(CancellationToken cancellationToken = default)
    {
        if (_ran || _policy is null)
        {
            throw new InvalidOperationException("Create a fresh simulation for each evaluation.");
        }

        _ran = true;
        int nextDecision = 0;
        while (_tick < _scenario.MaximumTicks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_tick == nextDecision)
            {
                // The decision grid and thus every loop boundary stay the same; only the policy call is skipped.
                if (_changed || !_policy.DecidesOnChangesOnly)
                {
                    _changed = false;
                    int count = 0;
                    foreach (var action in _policy.Decide(Snapshot(), _definitions, _scenario))
                    {
                        if (++count > 256)
                        {
                            throw new InvalidOperationException("Policy exceeded its command budget.");
                        }

                        // A decision with commands is followed by another, also when a command was rejected.
                        Apply(action, out _);
                    }
                }
                nextDecision = (int)Math.Min(_scenario.MaximumTicks, (long)_tick + _scenario.DecisionIntervalTicks);
            }
            AdvanceTo(nextDecision, cancellationToken);
        }
        return Result();
    }

    /// <summary>Applies and records a command at the current tick, without advancing time.</summary>
    internal bool Apply(EconomyAction action, out int orderId)
    {
        _changed = true;
        bool accepted = TryApply(action, out orderId);
        if (accepted)
        {
            _commands.Add(new(_tick, action, orderId));
        }
        return accepted;
    }

    /// <summary>Advances the shared event loop to an explicit boundary without invoking a policy.</summary>
    internal void AdvanceTo(int targetTick, CancellationToken cancellationToken)
    {
        if (targetTick < _tick || targetTick > _scenario.MaximumTicks)
        {
            throw new ArgumentOutOfRangeException(nameof(targetTick));
        }

        while (_tick < targetTick)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int boundary = Math.Min(targetTick, _transport.NextEventTick);
            boundary = (int)Math.Min(boundary, _passiveIncome.NextEventTick);
            if (_deployments.Count > 0)
            {
                boundary = Math.Min(boundary, _deployments.Min(d => d.Tick));
            }

            int safe = SafeTicks(boundary - _tick);
            if (safe > 0)
            {
                AdvanceBulk(safe);
                _skipped += Math.Max(0, safe - 1);
            }
            else
            {
                _tick++;
                AdvanceProductionTick();
            }
            for (int i = 0; i < _deployments.Count; i++)
            {
                var deployment = _deployments[i];
                if (deployment.Tick != _tick)
                {
                    continue;
                }

                _buildings.Add(new(++_nextBuilding, deployment.Product, 0, deployment.SourceId));
                _completions.Add(new(_tick, deployment.Order, deployment.Product, _nextBuilding));
                _deployments.RemoveAt(i--);
                _changed = true;
            }
            SynchronizeTransport();
            long passive = _passiveIncome.AdvanceTo(_tick), delivered = _transport.AdvanceTo(_tick);
            _passiveIncomeTotal = checked(_passiveIncomeTotal + passive);
            _tankerIncome = checked(_tankerIncome + delivered);
            _resources = checked(_resources + passive + delivered);
            _changed |= passive + delivered != 0;
            _events++;
            Observe();
        }
    }

    /// <summary>Captures a detached result, including replay and measurement data.</summary>
    internal EconomyResult Result()
    {
        var state = Snapshot();
        return new(_tick, _resources, _tankerIncome, _passiveIncomeTotal, state.Buildings, state.Units,
            _history.ToArray(), _commands.ToArray(), _stalled, _events, _skipped, _completions.ToArray(), state.Orders, state.Sources);
    }

    /// <summary>Creates a detached observation for policy evaluation and results.</summary>
    internal EconomyObservation Snapshot() => new(_tick, _resources, _buildings.ToArray(),
        new Dictionary<int, EconomyUnitCount>(_units), _orders.Select(o => new EconomyOrderView(o.Id, o.ProducerId,
            o.Product.Id, o.Count, o.Remaining, o.Accumulator, o.TargetId, o.Paused))
            .Concat(_deployments.Select(d => new EconomyOrderView(d.Order, 0, d.Product, 1, 0, 0, null, false))).ToArray(), Sources());

    /// <summary>Describes stock, extractor, pending deployment and assigned tankers of every source.</summary>
    private EconomySourceObservation[] Sources() => _scenario.Sources.Select((s, i) => new EconomySourceObservation(i + 1,
        _transport.Oil(i + 1), s.TravelTicks, _buildings.FirstOrDefault(b => b.SourceId == i + 1)?.Id ?? 0,
        _deployments.Any(d => d.SourceId == i + 1), _transport.Tankers(i + 1))).ToArray();

    /// <summary>Finds the longest prefix without a completion or resource exhaustion.</summary>
    private int SafeTicks(int maximum)
    {
        int low = 0, high = maximum;
        var rates = Rates();
        while (low < high)
        {
            int middle = low + (high - low + 1) / 2;
            long steps = Steps(_tick + middle) - Steps(_tick);
            long cost = 0;
            bool safe = true;
            foreach (var o in _orders)
            {
                if (o.Paused)
                {
                    continue;
                }

                if (_resources == 0)
                {
                    break;
                }

                long paid = (o.Accumulator + steps * rates[o.Id]) / _definitions.ResourceScale;
                if (paid >= o.Remaining)
                {
                    safe = false;
                    break;
                }
                cost += paid;
            }
            // Strict inequality keeps the ordering of resource starvation at the boundary exact.
            if (_resources > 0 && cost >= _resources)
            {
                safe = false;
            }

            if (safe)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }
        return low;
    }

    /// <summary>Advances an interval with constant production rates and no completed order.</summary>
    private void AdvanceBulk(int ticks)
    {
        var rates = Rates();
        long steps = Steps(_tick + ticks) - Steps(_tick);
        foreach (var o in _orders)
        {
            if (o.Paused)
            {
                continue;
            }

            if (_resources == 0)
            {
                _stalled += ticks;
                continue;
            }
            long progress = o.Accumulator + steps * rates[o.Id];
            int payment = checked((int)(progress / _definitions.ResourceScale));
            o.Accumulator = progress % _definitions.ResourceScale;
            o.Remaining -= payment;
            _resources -= payment;
        }
        _tick += ticks;
    }

    /// <summary>Processes all production substeps of one boundary tick in stable order.</summary>
    private void AdvanceProductionTick()
    {
        var stalled = _stalledOrders;
        stalled.Clear();
        for (long step = Steps(_tick - 1); step < Steps(_tick); step++)
        {
            var rates = Rates();
            // Completions remove orders, so the step iterates over a copy.
            _orderBuffer.Clear();
            _orderBuffer.AddRange(_orders);
            foreach (var o in _orderBuffer)
            {
                if (o.Paused)
                {
                    continue;
                }

                if (_resources == 0)
                {
                    stalled.Add(o.Id);
                    continue;
                }
                o.Accumulator += rates[o.Id];
                long wanted = Math.Min(o.Remaining, o.Accumulator / _definitions.ResourceScale);
                int paid = checked((int)Math.Min(_resources, wanted));
                o.Remaining -= paid;
                _resources -= paid;
                o.Accumulator -= (long)paid * _definitions.ResourceScale;
                if (paid < wanted)
                {
                    stalled.Add(o.Id);
                }

                if (o.Remaining == 0)
                {
                    Complete(o);
                }
            }
        }
        _stalled += stalled.Count;
    }

    /// <summary>Calculates absolute scheduler steps, preserving the rational game tick cadence.</summary>
    private long Steps(int tick) => (long)tick * _definitions.StepsPerSecond / _definitions.TicksPerSecond;

    /// <summary>
    /// Gets the rate of every order. Rates depend only on the set of orders, so they are recomputed only after an
    /// order was added or removed. The returned dictionary is reused and changes at the next recomputation.
    /// </summary>
    private Dictionary<int, int> Rates()
    {
        if (_ratesValid)
        {
            return _rates;
        }

        _shares.Clear();
        foreach (var o in _orders)
        {
            if (o.TargetId is null)
            {
                _shares[o.ProducerId] = _shares.GetValueOrDefault(o.ProducerId) + 1;
            }
        }

        _rates.Clear();
        foreach (var o in _orders)
        {
            _rates.Add(o.Id, _definitions.Rules.EffectiveRate(o.BaseRate, o.TargetId is null ? _shares[o.ProducerId] : 1,
                o.Product.IsBuilding || o.TargetId is not null, _scenario.BuildingSpeed));
        }

        _ratesValid = true;
        return _rates;
    }

    /// <summary>Applies one valid abstract command; unsupported or unavailable actions are rejected.</summary>
    private bool TryApply(EconomyAction action, out int orderId)
    {
        orderId = 0;
        if (action.Kind == EconomyActionKind.Wait)
        {
            return true;
        }

        if (action.Kind == EconomyActionKind.Deploy)
        {
            if (!_definitions.Products.TryGetValue(action.ProductId, out var vehicle) || vehicle.DeploymentTarget == 0 ||
                _units.GetValueOrDefault(vehicle.Id)?.Available is not > 0 ||
                _buildings.Count(b => b.DefinitionId == vehicle.DeploymentTarget) + _deployments.Count(d => d.Product == vehicle.DeploymentTarget) >=
                    _definitions.Products[vehicle.DeploymentTarget].MaximumCount)
            {
                return false;
            }

            int travel = 0;
            if (_definitions.Products[vehicle.DeploymentTarget].IsExtractor)
            {
                if (action.SourceId < 1 || action.SourceId > _scenario.Sources.Length || _transport.Oil(action.SourceId) == 0 ||
                    _buildings.Any(b => b.SourceId == action.SourceId) || _deployments.Any(d => d.SourceId == action.SourceId))
                {
                    return false;
                }

                travel = VehicleTravel(vehicle, _scenario.Sources[action.SourceId - 1].TravelTicks);
            }
            else if (action.SourceId != 0)
            {
                return false;
            }

            var unit = _units[vehicle.Id];
            _units[vehicle.Id] = unit with
            {
                Deployed = unit.Deployed + 1
            };
            orderId = ++_nextOrder;
            _deployments.Add((checked(_tick + Math.Max(1, vehicle.DeploymentTicks) + travel), vehicle.DeploymentTarget, orderId, action.SourceId));
            return true;
        }
        if (action.Kind is EconomyActionKind.PauseUpgrade or EconomyActionKind.ResumeUpgrade)
        {
            var upgrade = _orders.FirstOrDefault(o => o.TargetId == action.TargetId);
            if (upgrade is null || action.Kind == EconomyActionKind.ResumeUpgrade && _orders.Any(o => o.TargetId is not null && !o.Paused))
            {
                return false;
            }

            upgrade.Paused = action.Kind == EconomyActionKind.PauseUpgrade;
            orderId = upgrade.Id;
            return true;
        }
        var producer = _buildings.FirstOrDefault(b => b.Id == action.ProducerId);
        if (producer is null)
        {
            return false;
        }

        if (action.Kind == EconomyActionKind.Upgrade)
        {
            var target = _buildings.FirstOrDefault(b => b.Id == action.TargetId);
            if (target is null || !_definitions.Products[producer.DefinitionId].IsResearch ||
                !_definitions.Products[target.DefinitionId].Upgradeable || target.Level >= _scenario.MaximumTechnologyLevel ||
                _orders.Any(o => o.TargetId is not null && (!o.Paused || o.TargetId == target.Id ||
                    _definitions.Products[target.DefinitionId].FactionWideLevel && o.Product.FactionWideLevel)))
            {
                return false;
            }

            var price = _definitions.Upgrades[producer.Level];
            orderId = ++_nextOrder;
            _orders.Add(new(orderId, producer.Id, _definitions.Products[target.DefinitionId], 1, price.Cost, price.BaseRate, target.Id));
            _ratesValid = false;
            return true;
        }
        if (action.Kind != EconomyActionKind.Produce || !_definitions.Products.TryGetValue(action.ProductId, out var product) ||
            producer.DefinitionId != product.ProducerId || producer.Level < product.RequiredLevel ||
            product.RequiredLevel > _scenario.MaximumTechnologyLevel || action.Quantity <= 0 || action.Quantity > _definitions.MaximumQueueCount)
        {
            return false;
        }

        if (product.RequiredWeaponsDefinitionId != 0 && !_buildings.Any(b => b.DefinitionId == product.RequiredWeaponsDefinitionId && b.Level >= product.RequiredWeaponsLevel))
        {
            return false;
        }

        if (product.IsBuilding && (action.Quantity != 1 || _buildings.Count(b => b.DefinitionId == product.Id) +
            _orders.Count(o => o.Product.Id == product.Id && o.TargetId is null) >= product.MaximumCount))
        {
            return false;
        }

        var existing = _orders.FirstOrDefault(o => !product.IsBuilding && o.TargetId is null && o.ProducerId == producer.Id && o.Product.Id == product.Id);
        if (existing is not null)
        {
            if (existing.Count + action.Quantity > _definitions.MaximumQueueCount)
            {
                return false;
            }

            existing.Count += action.Quantity;
            orderId = existing.Id;
            return true;
        }
        orderId = ++_nextOrder;
        _orders.Add(new(orderId, producer.Id, product, action.Quantity, product.Cost, product.BaseRate, null));
        _ratesValid = false;
        return true;
    }

    /// <summary>Completes exactly one copy and updates unit provenance or building levels.</summary>
    private void Complete(Order order)
    {
        int? completedBuilding = null;
        if (order.TargetId is int target)
        {
            int index = _buildings.FindIndex(b => b.Id == target);
            int level = _buildings[index].Level + 1;
            for (int i = 0; i < _buildings.Count; i++)
            {
                if (i == index || order.Product.FactionWideLevel && _buildings[i].DefinitionId == order.Product.Id)
                {
                    _buildings[i] = _buildings[i] with
                    {
                        Level = level
                    };
                }
            }
        }
        else if (order.Product.IsBuilding)
        {
            int level = order.Product.FactionWideLevel ? _buildings.Where(b => b.DefinitionId == order.Product.Id).Select(b => b.Level).DefaultIfEmpty().Max() : 0;
            _buildings.Add(new(++_nextBuilding, order.Product.Id, level));
            _passiveIncome.Add(order.Product.PassiveIncome, firstTick: _tick);
            completedBuilding = _nextBuilding;
            if (order.Product.GrantedUnitId is int unit)
            {
                AddUnit(unit, granted: true);
            }
        }
        else
        {
            AddUnit(order.Product.Id, granted: false);
        }

        _completions.Add(new(_tick, order.Id, order.Product.Id, completedBuilding));
        _changed = true;
        if (--order.Count == 0)
        {
            _orders.Remove(order);
            _ratesValid = false;
        }
        else
        {
            order.Remaining = order.Cost;
            order.Accumulator = 0;
        }
    }

    /// <summary>Adds one completed or automatically granted unit.</summary>
    private void AddUnit(int id, bool granted)
    {
        var count = _units.GetValueOrDefault(id) ?? new();
        _units[id] = granted ? count with
        {
            Granted = count.Granted + 1
        } : count with
        {
            Produced = count.Produced + 1
        };
    }

    /// <summary>
    /// Scales a tanker's one-way trip to a vehicle's speed. The trip adds the mean dock ticks to the free drive,
    /// because the approach within the docks' zone is part of the distance; the tanker's docking time is not removed.
    /// </summary>
    private int VehicleTravel(EconomyProduct vehicle, int travelTicks)
    {
        int tankerTicks = checked(travelTicks + (_definitions.Rules.ExtractorDockTicks + _definitions.Rules.StationDockTicks) / 2);
        return vehicle.MovementSpeed > 0 && _tankerSpeed > 0
            ? checked((int)Math.Ceiling(tankerTicks * _tankerSpeed / vehicle.MovementSpeed)) : tankerTicks;
    }

    /// <summary>Passes the current buildings and available tankers to the transport after production changes.</summary>
    private void SynchronizeTransport()
    {
        int tankers = 0;
        foreach (int id in _tankerIds)
        {
            tankers += _units.GetValueOrDefault(id)?.Available ?? 0;
        }

        _transport.Synchronize(_tick, _buildings, tankers);
    }

    /// <summary>Records a sparse time series, including the initial and final states.</summary>
    private void Observe()
    {
        if (_history.Count > 0 && _tick - _history[^1].Tick < _definitions.TicksPerSecond && _tick != _scenario.MaximumTicks)
        {
            return;
        }

        int available = 0, queued = 0;
        foreach (var unit in _units.Values)
        {
            available += unit.Available;
        }

        foreach (var o in _orders)
        {
            if (!o.Product.IsBuilding)
            {
                queued += o.Count;
            }
        }

        _history.Add(new(_tick, _resources, available, queued, _tankerIncome, _passiveIncomeTotal));
    }

    /// <summary>Private mutable payment state for one product or upgrade queue.</summary>
    private sealed class Order(int id, int producer, EconomyProduct product, int count, int cost, int rate, int? target)
    {
        public int Id = id, ProducerId = producer, Count = count, Cost = cost, Remaining = cost, BaseRate = rate;
        public EconomyProduct Product = product;
        public int? TargetId = target;
        public long Accumulator;
        public bool Paused;
    }
}
