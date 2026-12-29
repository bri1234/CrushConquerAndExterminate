namespace GameAi.BuildOrder;

/// <summary>
/// Counts of one observation that the interpreter updates while it issues commands in the same
/// decision, so that later steps see the effect of earlier commands.
/// </summary>
/// <remarks>
/// One instance serves every decision of an interpreter: <see cref="Reset"/> clears and refills the
/// collections, which keep their capacity, so a decision allocates almost nothing. The counters of a
/// definition are arrays indexed by the definition identifier, because the interpreter reads them for
/// every step of every decision; they grow when an observation names a larger identifier than the catalog.
/// The effective level of a building is kept by its position in <see cref="Buildings"/>.
/// </remarks>
internal sealed class ObservedState
{
    private readonly BuildOrderCatalog _catalog;
    private int[] _operational, _construction, _deploying, _available, _production, _level;
    private readonly Dictionary<int, int> _orders = [], _queued = [];
    private readonly List<int> _effectiveLevels = [];
    private readonly HashSet<(int Producer, int Product)> _unitOrders = [];
    private readonly List<BuildOrderSource> _freeSources = [];
    private readonly List<BuildOrderBuilding> _buildings = [];
    private long _resources;
    private long _outstanding;

    /// <summary>Operational buildings in stable identifier order.</summary>
    public IReadOnlyList<BuildOrderBuilding> Buildings => _buildings;

    /// <summary>Whether an upgrade is running; the game runs one at a time.</summary>
    public bool UpgradeRunning
    {
        get; private set;
    }

    /// <summary>Creates an empty state for the decisions of one interpreter, with counters for every catalog definition.</summary>
    public ObservedState(BuildOrderCatalog catalog)
    {
        _catalog = catalog;
        int size = catalog.Products.Count == 0 ? 0 : catalog.Products.Keys.Max() + 1;
        _operational = new int[size];
        _construction = new int[size];
        _deploying = new int[size];
        _available = new int[size];
        _production = new int[size];
        _level = new int[size];
    }

    /// <summary>Replaces all counts with those of an observation: buildings, units, orders, levels, outstanding costs and free sources.</summary>
    public void Reset(BuildOrderObservation observation)
    {
        Array.Clear(_operational);
        Array.Clear(_construction);
        Array.Clear(_deploying);
        Array.Clear(_available);
        Array.Clear(_production);
        Array.Clear(_level);
        _orders.Clear();
        _queued.Clear();
        _effectiveLevels.Clear();
        _unitOrders.Clear();
        _freeSources.Clear();
        _buildings.Clear();
        _resources = observation.Resources;
        _outstanding = 0;
        UpgradeRunning = false;

        for (int i = 0; i < observation.Buildings.Count; i++)
        {
            _buildings.Add(observation.Buildings[i]);
        }

        _buildings.Sort(static (a, b) => a.Id.CompareTo(b.Id));
        foreach (var building in _buildings)
        {
            Increment(ref _operational, building.DefinitionId, 1);
            Set(ref _level, building.DefinitionId, Math.Max(Level(building.DefinitionId), building.Level));
            _effectiveLevels.Add(building.Level);
        }
        foreach (var unit in observation.Units)
        {
            Increment(ref _available, unit.Key, unit.Value);
        }

        for (int i = 0; i < observation.Orders.Count; i++)
        {
            if (!observation.Orders[i].Paused)
            {
                Count(observation.Orders[i]);
            }
        }

        for (int i = 0; i < observation.Sources.Count; i++)
        {
            if (observation.Sources[i] is { Oil: > 0, HasExtractor: false, Deploying: false } source)
            {
                _freeSources.Add(source);
            }
        }

        _freeSources.Sort(static (a, b) => a.TravelTicks != b.TravelTicks ? a.TravelTicks.CompareTo(b.TravelTicks) : a.Id.CompareTo(b.Id));
    }

    /// <summary>Whether the k-th occurrence of a step is reached when work in progress is counted.</summary>
    public bool Started(BuildStep step, int k) => step.Kind switch
    {
        BuildStepKind.Building => Get(_operational, step.Value) + Get(_construction, step.Value) >= k,
        BuildStepKind.Extractor => Get(_operational, step.Value) + Get(_deploying, step.Value) + VehiclesUnderway(step.Value) >= k,
        BuildStepKind.Unit => Get(_available, step.Value) + Get(_production, step.Value) >= k,
        BuildStepKind.Upgrade => Upgraded(step.Value, k, effective: true) >= step.Buildings,
        _ => true,
    };

    /// <summary>Whether the k-th occurrence of a step is reached by finished work alone.</summary>
    public bool Completed(BuildStep step, int k) => step.Kind switch
    {
        BuildStepKind.Building or BuildStepKind.Extractor => Get(_operational, step.Value) >= k,
        BuildStepKind.Unit => Get(_available, step.Value) >= k,
        BuildStepKind.Upgrade => Upgraded(step.Value, k, effective: false) >= step.Buildings,
        _ => true,
    };

    /// <summary>Gets the highest operational level of a definition.</summary>
    public int Level(int id) => Get(_level, id);

    /// <summary>Gets the level of the building at a position of <see cref="Buildings"/>, counting an upgrade already in progress.</summary>
    public int EffectiveBuildingLevel(int index) => _effectiveLevels[index];

    /// <summary>Counts the buildings of a definition that reach a level, optionally counting upgrades in progress.</summary>
    private int Upgraded(int id, int level, bool effective)
    {
        int count = 0;
        for (int i = 0; i < _buildings.Count; i++)
        {
            var b = _buildings[i];
            if (b.DefinitionId == id && (effective ? _effectiveLevels[i] : b.Level) >= level)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Counts the running orders of a producer; upgrades and deployments occupy no producer.</summary>
    public int Orders(int producerId) => _orders.GetValueOrDefault(producerId);

    /// <summary>Counts the copies still to be produced at a producer.</summary>
    public int Queued(int producerId) => _queued.GetValueOrDefault(producerId);

    /// <summary>Whether a producer already runs an order for a unit, whose queue can be extended.</summary>
    public bool HasUnitOrder(int producerId, int productId) => _unitOrders.Contains((producerId, productId));

    /// <summary>Counts available and ordered deployment vehicles of an extractor.</summary>
    public int VehiclesUnderway(int extractorId) => _catalog.DeploymentVehicle(extractorId) is { } vehicle
        ? Get(_available, vehicle.Id) + Get(_production, vehicle.Id) : 0;

    /// <summary>Counts operational and deploying extractors of a definition.</summary>
    public int Extractors(int extractorId) => Get(_operational, extractorId) + Get(_deploying, extractorId);

    /// <summary>Counts available units of a definition.</summary>
    public int Available(int unitId) => Get(_available, unitId);

    /// <summary>Counts sources with oil that have neither an extractor nor a pending deployment.</summary>
    public int FreeSources => _freeSources.Count;

    /// <summary>Applies the funding rule: running orders plus the new cost may exceed the resources by at most the credit.</summary>
    public bool Affordable(int cost, int credit) => _outstanding + cost - _resources <= credit;

    /// <summary>Records one more copy ordered at a producer.</summary>
    public void AddOrder(int producerId, BuildOrderProduct product)
    {
        _outstanding += product.Cost;
        _queued[producerId] = _queued.GetValueOrDefault(producerId) + 1;
        if (product.IsBuilding)
        {
            Increment(ref _construction, product.Id, 1);
            _orders[producerId] = _orders.GetValueOrDefault(producerId) + 1;
            return;
        }
        Increment(ref _production, product.Id, 1);
        if (_unitOrders.Add((producerId, product.Id)))
        {
            _orders[producerId] = _orders.GetValueOrDefault(producerId) + 1;
        }
    }

    /// <summary>Records an upgrade of the building at a position of <see cref="Buildings"/> by one level.</summary>
    public void AddUpgrade(int index, int cost)
    {
        _outstanding += cost;
        UpgradeRunning = true;
        _effectiveLevels[index] = _buildings[index].Level + 1;
    }

    /// <summary>Takes the free source with the shortest trip for a deploying vehicle.</summary>
    public BuildOrderSource DeployOn(int extractorId, int vehicleId)
    {
        var source = _freeSources[0];
        _freeSources.RemoveAt(0);
        Increment(ref _available, vehicleId, -1);
        Increment(ref _deploying, extractorId, 1);
        return source;
    }

    /// <summary>Counts one running order and its outstanding cost.</summary>
    private void Count(BuildOrderProductionOrder order)
    {
        if (order.Deploying)
        {
            Increment(ref _deploying, order.ProductId, 1);
            return;
        }
        _outstanding += order.RemainingCost;
        if (order.UpgradeTargetId is int targetId)
        {
            UpgradeRunning = true;
            for (int i = 0; i < _buildings.Count; i++)
            {
                if (_buildings[i].Id != targetId)
                {
                    continue;
                }

                _effectiveLevels[i] = _buildings[i].Level + 1;
                break;
            }
            return;
        }
        _orders[order.ProducerId] = _orders.GetValueOrDefault(order.ProducerId) + 1;
        _queued[order.ProducerId] = _queued.GetValueOrDefault(order.ProducerId) + order.RemainingCount;
        if (!_catalog.Products.TryGetValue(order.ProductId, out var product))
        {
            return;
        }

        _outstanding += (long)(order.RemainingCount - 1) * product.Cost;
        if (product.IsBuilding)
        {
            Increment(ref _construction, product.Id, order.RemainingCount);
        }
        else
        {
            Increment(ref _production, product.Id, order.RemainingCount);
            _unitOrders.Add((order.ProducerId, product.Id));
        }
    }

    /// <summary>Reads a counter; identifiers beyond the array have not been counted.</summary>
    private static int Get(int[] counts, int id) => (uint)id < (uint)counts.Length ? counts[id] : 0;

    /// <summary>Adds to a counter.</summary>
    private static void Increment(ref int[] counts, int id, int amount) => Set(ref counts, id, Get(counts, id) + amount);

    /// <summary>Sets a counter, growing the array for an identifier beyond it.</summary>
    private static void Set(ref int[] counts, int id, int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        if (id >= counts.Length)
        {
            Array.Resize(ref counts, id + 1);
        }

        counts[id] = value;
    }
}
