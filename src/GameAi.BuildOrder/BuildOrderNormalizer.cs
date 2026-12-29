namespace GameAi.BuildOrder;

/// <summary>
/// Turns any build order into a valid, canonical form for one catalog and initial state: inserts
/// missing prerequisites, removes steps that can never be executed and removes entries without effect.
/// </summary>
/// <remarks>
/// The k-th step of a definition in the input keeps its target "at least k". An inserted prerequisite
/// that already reaches this target covers the step, which is then dropped; so inserting a
/// prerequisite never doubles a building listed later, and normalizing twice changes nothing.
/// Upgrade steps target one level above the highest level listed before them unless they name a level,
/// and leave the normalizer with an explicit level, so that their meaning does not depend on their
/// position. The virtual state keeps the level of every building and upgrades buildings in the order
/// of the interpreter. Every change is recorded as a <see cref="BuildOrderDiagnostic"/> for <see cref="BuildOrderValidator"/>.
/// </remarks>
public sealed class BuildOrderNormalizer
{
    private readonly BuildOrderCatalog _catalog;
    private readonly Dictionary<int, int> _initialCount = [], _initialLevel = [];
    private readonly Dictionary<int, int> _count = [];
    private readonly Dictionary<int, List<int>> _levels = [];
    private readonly Dictionary<int, int> _listed = [], _emitted = [], _listedLevels = [];
    private readonly Dictionary<int, bool> _producible = [];
    private readonly List<(BuildStep Entry, int Index)> _output = [];
    private readonly List<BuildOrderDiagnostic> _diagnostics = [];
    private int _index;
    private bool _inSustain;

    /// <summary>Starts the virtual state from the initial buildings, levels and units.</summary>
    private BuildOrderNormalizer(BuildOrderCatalog catalog, BuildOrderInitialState initial)
    {
        _catalog = catalog;
        foreach (var building in initial.Buildings.OrderBy(b => b.Id))
        {
            _initialCount[building.DefinitionId] = _initialCount.GetValueOrDefault(building.DefinitionId) + 1;
            _initialLevel[building.DefinitionId] = Math.Max(_initialLevel.GetValueOrDefault(building.DefinitionId), building.Level);
            Levels(building.DefinitionId).Add(building.Level);
        }
        foreach (var unit in initial.Units)
        {
            _initialCount[unit.Key] = _initialCount.GetValueOrDefault(unit.Key) + unit.Value;
        }

        foreach (var pair in _initialCount)
        {
            _count[pair.Key] = pair.Value;
        }
    }

    /// <summary>Normalizes a build order; the result depends only on the catalog and the initial state.</summary>
    public static BuildOrderStrategy Normalize(BuildOrderStrategy strategy, BuildOrderCatalog catalog, BuildOrderInitialState initial) =>
        Run(strategy, catalog, initial).Normalized;

    /// <summary>Normalizes a build order and returns every change as a finding about the input entry that caused it.</summary>
    internal static (BuildOrderStrategy Normalized, IReadOnlyList<BuildOrderDiagnostic> Diagnostics) Run(BuildOrderStrategy strategy,
        BuildOrderCatalog catalog, BuildOrderInitialState initial)
    {
        var normalizer = new BuildOrderNormalizer(catalog, initial);
        for (int i = 0; i < strategy.Steps.Count; i++)
        {
            var entry = strategy.Steps[i];
            normalizer._index = i;
            if (entry.IsStep)
            {
                normalizer.Add(entry, listed: true);
            }
            else
            {
                normalizer._output.Add((entry, i));
            }
        }
        normalizer._inSustain = true;
        var sustain = new List<int>();
        var seen = new HashSet<int>();
        for (int i = 0; i < strategy.Sustain.Count; i++)
        {
            int unit = strategy.Sustain[i];
            normalizer._index = i;
            if (!catalog.Products.TryGetValue(unit, out var product) || product.IsBuilding)
            {
                throw new ArgumentException($"Sustain entries must be units: {unit}.");
            }

            if (!seen.Add(unit))
            {
                normalizer.Report(BuildOrderDiagnosticKind.Redundant, unit, $"Unit {unit} is already sustained.");
                continue;
            }
            if (!normalizer.Producible(product))
            {
                normalizer.Report(BuildOrderDiagnosticKind.Unreachable, unit, $"Unit {unit} can never be produced in this match.");
                continue;
            }
            normalizer.RequireProducer(product);
            sustain.Add(unit);
        }
        var steps = normalizer.Cleanup(strategy, sustain.Count > 0);
        return (new(steps, sustain, strategy.Credit, strategy.MaxOrdersPerProducer), normalizer._diagnostics);
    }

    /// <summary>Appends a step after its missing prerequisites, or drops it when it is covered or can never be executed.</summary>
    private void Add(BuildStep step, bool listed)
    {
        if (!_catalog.Products.TryGetValue(step.Value, out var product))
        {
            throw new ArgumentException($"Unknown definition in build order: {step.Value}.");
        }

        if (step.Kind == BuildStepKind.Upgrade)
        {
            AddUpgrade(step, product, listed);
            return;
        }
        if (step.Kind != KindOf(product))
        {
            throw new ArgumentException($"Step kind {step.Kind} does not match definition {product.Id}.");
        }

        int target = Target(_listed, _emitted, product.Id, step.TargetCount, listed);
        if (target <= _emitted.GetValueOrDefault(product.Id))
        {
            Report(BuildOrderDiagnosticKind.Redundant, product.Id, $"{step.Kind} {product.Id} is already covered by an inserted prerequisite.");
            return;
        }
        if (target > product.MaximumCount)
        {
            Report(BuildOrderDiagnosticKind.Unreachable, product.Id, $"At most {product.MaximumCount} of {step.Kind} {product.Id} are allowed.");
            return;
        }
        if (target > Count(product.Id))
        {
            if (!Producible(product))
            {
                Report(BuildOrderDiagnosticKind.Unreachable, product.Id, $"{step.Kind} {product.Id} can never be produced in this match.");
                return;
            }
            RequireProducer(product);
            int added = target - Count(product.Id);
            _count[product.Id] = target;
            if (product.IsBuilding)
            {
                Levels(product.Id).AddRange(Enumerable.Repeat(0, added));
            }

            if (product.GrantedUnitId is int granted)
            {
                _count[granted] = Count(granted) + added;
            }
        }
        if (!listed)
        {
            Report(BuildOrderDiagnosticKind.MissingPrerequisite, product.Id, $"{step.Kind} {product.Id} must precede this entry.");
        }

        _emitted[product.Id] = Math.Max(_emitted.GetValueOrDefault(product.Id), target);
        _output.Add((step, _index));
    }

    /// <summary>
    /// Appends an upgrade step with an explicit level after the buildings and the research building it
    /// needs, or drops it when enough buildings already reach the level or it can never be executed.
    /// </summary>
    private void AddUpgrade(BuildStep step, BuildOrderProduct product, bool listed)
    {
        int level = step.TargetCount > 0 ? step.TargetCount : _listedLevels.GetValueOrDefault(product.Id) + 1;
        if (listed)
        {
            _listedLevels[product.Id] = Math.Max(_listedLevels.GetValueOrDefault(product.Id), level);
        }

        if (Upgraded(product.Id, level) >= step.Buildings)
        {
            Report(BuildOrderDiagnosticKind.Redundant, product.Id, $"{step.Buildings} of {product.Id} already reach level {level}.");
            return;
        }
        if (!product.Upgradeable || level > _catalog.TechnologyLimit || step.Buildings > product.MaximumCount)
        {
            Report(BuildOrderDiagnosticKind.Unreachable, product.Id, product.Upgradeable
                ? $"Level {level} of {step.Buildings} of {product.Id} exceeds the technology limit {_catalog.TechnologyLimit} or the building limit."
                : $"Building {product.Id} cannot be upgraded.");
            return;
        }
        if (!Exists(product.Id) || !Upgradable(product) || Count(product.Id) < step.Buildings && !Producible(product))
        {
            Report(BuildOrderDiagnosticKind.Unreachable, product.Id, $"Building {product.Id} or the research building is never available.");
            return;
        }
        // One missing building is inserted like any prerequisite; several need an explicit total count.
        if (Count(product.Id) < step.Buildings)
        {
            Add(new(KindOf(product), product.Id, step.Buildings > 1 ? step.Buildings : 0), listed: false);
        }

        RequireBuilding(_catalog.ResearchBuilding()!.Id);
        Raise(product.Id, level, step.Buildings);
        if (!listed)
        {
            Report(BuildOrderDiagnosticKind.MissingPrerequisite, product.Id, $"Upgrade of {product.Id} to level {level} must precede this entry.");
        }

        _output.Add((step with
        {
            TargetCount = level
        }, _index));
    }

    /// <summary>
    /// Raises virtual buildings of a definition to a level until the given number reaches it, taking the
    /// highest building below the level first and the earlier one among equal levels, like the interpreter.
    /// </summary>
    private void Raise(int id, int level, int buildings)
    {
        var levels = Levels(id);
        for (int reached = Upgraded(id, level); reached < buildings; reached++)
        {
            int next = -1;
            for (int i = 0; i < levels.Count; i++)
            {
                if (levels[i] < level && (next < 0 || levels[i] > levels[next]))
                {
                    next = i;
                }
            }

            levels[next] = level;
        }
    }

    /// <summary>Inserts the steps that must precede the production of one more copy of a product.</summary>
    private void RequireProducer(BuildOrderProduct product)
    {
        if (product.IsExtractor)
        {
            var vehicle = _catalog.DeploymentVehicle(product.Id)!;
            if (Count(vehicle.Id) > 0)
            {
                _count[vehicle.Id]--;
            }
            else
            {
                RequireProducer(vehicle);
            }

            return;
        }
        RequireBuilding(product.ProducerId);
        RequireLevel(product.ProducerId, product.RequiredLevel);
        if (product.RequiredWeaponsDefinitionId == 0)
        {
            return;
        }

        RequireBuilding(product.RequiredWeaponsDefinitionId);
        RequireLevel(product.RequiredWeaponsDefinitionId, product.RequiredWeaponsLevel);
    }

    /// <summary>Inserts a building step when no building of the definition exists at this point.</summary>
    private void RequireBuilding(int id)
    {
        if (Count(id) < 1)
        {
            Add(new(KindOf(_catalog.Products[id]), id), listed: false);
        }
    }

    /// <summary>Inserts an upgrade step when no building of the definition reaches a level at this point.</summary>
    private void RequireLevel(int id, int level)
    {
        if (Level(id) >= level)
        {
            return;
        }

        Add(new(BuildStepKind.Upgrade, id, level), listed: false);
        if (Level(id) < level)
        {
            throw new InvalidOperationException($"Level {level} of {id} is not reachable.");
        }
    }

    /// <summary>Whether one copy of a product can ever be made in this match, ignoring order and counts.</summary>
    private bool Producible(BuildOrderProduct product)
    {
        if (_producible.TryGetValue(product.Id, out bool known))
        {
            return known;
        }

        _producible[product.Id] = false;
        bool result = product.IsExtractor
            ? product.MaximumCount >= 1 && _catalog.DeploymentVehicle(product.Id) is { } vehicle &&
                (_initialCount.GetValueOrDefault(vehicle.Id) > 0 || Producible(vehicle))
            : (!product.IsBuilding || product.MaximumCount >= 1) && Exists(product.ProducerId) && Reachable(product.ProducerId, product.RequiredLevel) &&
                (product.RequiredWeaponsDefinitionId == 0 || Exists(product.RequiredWeaponsDefinitionId) &&
                    Reachable(product.RequiredWeaponsDefinitionId, product.RequiredWeaponsLevel));
        return _producible[product.Id] = result;
    }

    /// <summary>Whether a definition exists initially or can be made.</summary>
    private bool Exists(int id) => _initialCount.GetValueOrDefault(id) > 0 || _catalog.Products.TryGetValue(id, out var product) && Producible(product);

    /// <summary>Whether a building of the definition can reach a level.</summary>
    private bool Reachable(int id, int level) => level <= _initialLevel.GetValueOrDefault(id) ||
        level <= _catalog.TechnologyLimit && _catalog.Products.TryGetValue(id, out var product) && Upgradable(product);

    /// <summary>Whether a building can be upgraded at all in this match.</summary>
    private bool Upgradable(BuildOrderProduct product) => product.Upgradeable && _catalog.ResearchBuilding() is { } research && Exists(research.Id);

    /// <summary>Counts the virtual buildings or units of a definition at this point of the list.</summary>
    private int Count(int id) => _count.GetValueOrDefault(id);

    /// <summary>Gets the virtual levels of the buildings of a definition at this point of the list, in creation order.</summary>
    private List<int> Levels(int id) => _levels.TryGetValue(id, out var levels) ? levels : _levels[id] = [];

    /// <summary>Gets the virtual highest level of a definition at this point of the list.</summary>
    private int Level(int id) => _levels.TryGetValue(id, out var levels) && levels.Count > 0 ? levels.Max() : 0;

    /// <summary>Counts the virtual buildings of a definition that reach a level at this point of the list.</summary>
    private int Upgraded(int id, int level) => _levels.TryGetValue(id, out var levels) ? levels.Count(l => l >= level) : 0;

    /// <summary>
    /// Gets the target of a step: the listed occurrence for steps of the input, the explicit target or
    /// the next emitted occurrence for inserted prerequisites.
    /// </summary>
    private static int Target(Dictionary<int, int> listedCounts, Dictionary<int, int> emittedCounts, int id, int explicitTarget, bool listed)
    {
        if (!listed)
        {
            return explicitTarget > 0 ? explicitTarget : emittedCounts.GetValueOrDefault(id) + 1;
        }

        int target = explicitTarget > 0 ? explicitTarget : listedCounts.GetValueOrDefault(id) + 1;
        listedCounts[id] = Math.Max(listedCounts.GetValueOrDefault(id), target);
        return target;
    }

    /// <summary>Gets the step kind that names a product.</summary>
    private static BuildStepKind KindOf(BuildOrderProduct product) =>
        product.IsExtractor ? BuildStepKind.Extractor : product.IsBuilding ? BuildStepKind.Building : BuildStepKind.Unit;

    /// <summary>
    /// Removes <c>Wait</c> tokens at the ends and repeated ones, and parameter tokens that are overridden
    /// before the next step, repeat the value in effect or stand at the end without <c>Sustain</c>.
    /// </summary>
    private List<BuildStep> Cleanup(BuildOrderStrategy strategy, bool hasSustain)
    {
        var result = new List<BuildStep>();
        int credit = strategy.Credit, limit = strategy.MaxOrdersPerProducer;
        (int Value, int Index)? pendingCredit = null, pendingLimit = null;
        int? pendingWait = null;
        bool anyStep = false;
        void Flush()
        {
            if (pendingCredit is (int c, int creditIndex))
            {
                if (c != credit)
                {
                    result.Add(new(BuildStepKind.Credit, credit = c));
                }
                else
                {
                    Ineffective(creditIndex, "The credit repeats the value in effect.");
                }
            }
            if (pendingLimit is (int l, int limitIndex))
            {
                if (l != limit)
                {
                    result.Add(new(BuildStepKind.Limit, limit = l));
                }
                else
                {
                    Ineffective(limitIndex, "The limit repeats the value in effect.");
                }
            }
            pendingCredit = pendingLimit = null;
        }
        foreach (var (entry, index) in _output)
        {
            switch (entry.Kind)
            {
                case BuildStepKind.Wait:
                    if (!anyStep)
                    {
                        Ineffective(index, "A Wait before the first step has no effect.");
                    }
                    else if (pendingWait is not null)
                    {
                        Ineffective(index, "A repeated Wait has no effect.");
                    }
                    else
                    {
                        pendingWait = index;
                    }

                    break;
                case BuildStepKind.Credit:
                    if (pendingCredit is (_, int overriddenCredit))
                    {
                        Ineffective(overriddenCredit, "The credit is overridden before the next step.");
                    }

                    pendingCredit = (entry.Value, index);
                    break;
                case BuildStepKind.Limit:
                    if (pendingLimit is (_, int overriddenLimit))
                    {
                        Ineffective(overriddenLimit, "The limit is overridden before the next step.");
                    }

                    pendingLimit = (entry.Value, index);
                    break;
                default:
                    if (pendingWait is not null)
                    {
                        result.Add(new(BuildStepKind.Wait, 0));
                    }

                    pendingWait = null;
                    Flush();
                    result.Add(entry);
                    anyStep = true;
                    break;
            }
        }

        if (pendingWait is int wait)
        {
            Ineffective(wait, "A Wait after the last step has no effect.");
        }

        if (hasSustain)
        {
            Flush();
        }
        else
        {
            foreach (var pending in new[] { pendingCredit, pendingLimit })
            {
                if (pending is (_, int index))
                {
                    Ineffective(index, "A parameter after the last step has no effect without sustained units.");
                }
            }
        }

        return result;
    }

    /// <summary>Records a finding about the input entry that is being processed.</summary>
    private void Report(BuildOrderDiagnosticKind kind, int id, string message) => _diagnostics.Add(new(kind, _index, _inSustain, id, message));

    /// <summary>Records a <c>Wait</c> or parameter entry of the step list that has no effect.</summary>
    private void Ineffective(int index, string message) =>
        _diagnostics.Add(new(BuildOrderDiagnosticKind.Ineffective, index, InSustain: false, DefinitionId: 0, message));
}
