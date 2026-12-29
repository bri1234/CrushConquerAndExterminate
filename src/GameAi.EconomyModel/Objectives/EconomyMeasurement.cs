namespace GameAi.EconomyModel;

/// <summary>
/// Reads the measures of an objective from one finished run. Buildings, produced units and upgrade
/// levels are rebuilt over time from the initial state, the completions and the upgrade commands;
/// the other measures exist only at the end of the run, which is the scenario's time limit.
/// </summary>
internal sealed class EconomyMeasurement
{
    private readonly EconomyScenario _scenario;
    private readonly EconomyResult _result;
    private readonly EconomyDefinitions _definitions;
    private readonly int _end;

    /// <summary>Checks that the run lasted until the scenario's time limit.</summary>
    public EconomyMeasurement(EconomyScenario scenario, EconomyResult result, EconomyDefinitions definitions)
    {
        if (result.FinalTick != scenario.MaximumTicks)
        {
            throw new ArgumentException($"The run ended at tick {result.FinalTick} instead of the scenario's time limit {scenario.MaximumTicks}.");
        }

        _scenario = scenario;
        _result = result;
        _definitions = definitions;
        _end = scenario.MaximumTicks;
    }

    /// <summary>Gets the tick at which the run ended, the scenario's time limit.</summary>
    public int End => _end;

    /// <summary>Whether a measure has a course over time.</summary>
    public static bool IsTimed(EconomyMeasure measure) =>
        measure is EconomyMeasure.Buildings or EconomyMeasure.ProducedUnits or EconomyMeasure.UpgradeLevel;

    /// <summary>
    /// Resolves a selection to definition identifiers: a group name, a role or a definition identifier.
    /// Without a selection, building and unit measures select all buildings or units; upgrade levels
    /// need an upgradeable building, and the other measures take no selection.
    /// </summary>
    public static IReadOnlySet<int> Resolve(EconomyMeasure measure, string? select, EconomyDefinitions definitions)
    {
        bool? buildings = measure switch
        {
            EconomyMeasure.Buildings or EconomyMeasure.UpgradeLevel => true,
            EconomyMeasure.ProducedUnits or EconomyMeasure.AvailableUnits => false,
            _ => null,
        };
        if (buildings is null)
        {
            return select is null ? new HashSet<int>() : throw new ArgumentException($"{measure} takes no selection.");
        }

        var products = definitions.Products.Values;
        var selected = select switch
        {
            null when measure != EconomyMeasure.UpgradeLevel => products.Where(p => p.IsBuilding == buildings),
            EconomySelections.AllBuildings => products.Where(p => p.IsBuilding),
            EconomySelections.AllUnits => products.Where(p => !p.IsBuilding),
            EconomySelections.CombatUnits => products.Where(p => !p.IsBuilding && !p.IsTanker && p.DeploymentTarget == 0),
            not null when definitions.Resolve(select) is { } product => [product],
            _ => [],
        };
        var ids = selected.Select(p => p.Id).ToHashSet();
        if (ids.Count == 0 || ids.Any(id => definitions.Products[id].IsBuilding != buildings) ||
            measure == EconomyMeasure.UpgradeLevel && ids.Any(id => !definitions.Products[id].Upgradeable))
        {
            throw new ArgumentException($"The selection {select ?? "(none)"} does not fit {measure}.");
        }

        return ids;
    }

    /// <summary>Gets the value reached by a tick; measures without a course over time give their value at the end of the run.</summary>
    public double ValueAt(EconomyMeasure measure, string? select, EconomyValuation valuation, int tick)
    {
        var ids = Resolve(measure, select, _definitions);
        return IsTimed(measure) ? Increments(measure, ids, valuation).TakeWhile(i => i.Tick <= tick).Sum(i => i.Amount) : Final(measure, ids, valuation);
    }

    /// <summary>Sums the increments up to the target, each weighted by the time left until the end of the run.</summary>
    public double Discounted(EconomyMeasure measure, string? select, EconomyValuation valuation, double? target)
    {
        double total = 0, reached = 0, cap = target ?? double.PositiveInfinity;
        foreach (var (tick, amount) in Increments(measure, Resolve(measure, select, _definitions), valuation))
        {
            double counted = Math.Min(amount, cap - reached);
            if (counted <= 0)
            {
                break;
            }

            total += counted * (_end - tick) / _end;
            reached += counted;
        }
        return total;
    }

    /// <summary>Gets the first tick at which the value reaches the target, or the end of the run.</summary>
    public double TimeReached(EconomyMeasure measure, string? select, EconomyValuation valuation, double target)
    {
        double reached = 0;
        foreach (var (tick, amount) in Increments(measure, Resolve(measure, select, _definitions), valuation))
        {
            if ((reached += amount) >= target)
            {
                return tick;
            }
        }

        return _end;
    }

    /// <summary>Gets a measure without a course over time at the end of the run.</summary>
    private double Final(EconomyMeasure measure, IReadOnlySet<int> ids, EconomyValuation valuation) => measure switch
    {
        EconomyMeasure.Income => _result.TotalIncome,
        EconomyMeasure.TankerIncome => _result.TankerIncome,
        EconomyMeasure.PassiveIncome => _result.PassiveIncome,
        EconomyMeasure.Resources => _result.Resources,
        EconomyMeasure.StalledTicks => _result.StalledOrderTicks,
        EconomyMeasure.AvailableUnits => _result.Units.Where(u => ids.Contains(u.Key)).Sum(u => u.Value.Available * Price(u.Key, valuation)),
        _ => throw new ArgumentOutOfRangeException(nameof(measure)),
    };

    /// <summary>Lists the increases of a measure with a course over time in tick order; initial values appear at tick zero.</summary>
    private IEnumerable<(int Tick, double Amount)> Increments(EconomyMeasure measure, IReadOnlySet<int> ids, EconomyValuation valuation)
    {
        if (measure == EconomyMeasure.UpgradeLevel)
        {
            return LevelIncrements(ids);
        }

        bool buildings = measure == EconomyMeasure.Buildings;
        double initial = buildings ? _scenario.Buildings.Where(b => ids.Contains(b.DefinitionId)).Sum(b => Price(b.DefinitionId, valuation)) : 0;
        var completed = _result.Completions
            .Where(c => ids.Contains(c.ProductId) && (buildings ? c.BuildingId is not null : !_definitions.Products[c.ProductId].IsBuilding))
            .Select(c => (c.Tick, Price(c.ProductId, valuation)));
        return initial > 0 ? completed.Prepend((0, initial)) : completed;
    }

    /// <summary>
    /// Replays building levels like the simulation: new buildings start at zero or at the faction-wide
    /// level, and an upgrade raises its target, or every building of the definition when the level is
    /// faction-wide. Yields each rise of the highest level among the selected definitions.
    /// </summary>
    private IEnumerable<(int Tick, double Amount)> LevelIncrements(IReadOnlySet<int> ids)
    {
        var levels = _scenario.Buildings.Select((b, i) => (Id: i + 1, b.DefinitionId, b.Level))
            .ToDictionary(b => b.Id, b => (b.DefinitionId, b.Level));
        var targets = _result.Commands.Where(c => c.Action.Kind == EconomyActionKind.Upgrade).ToDictionary(c => c.OrderId, c => c.Action.TargetId);
        int Highest(int definitionId) => levels.Values.Where(b => b.DefinitionId == definitionId).Select(b => b.Level).DefaultIfEmpty().Max();
        int Selected() => levels.Values.Where(b => ids.Contains(b.DefinitionId)).Select(b => b.Level).DefaultIfEmpty().Max();
        int highest = Selected();
        if (highest > 0)
        {
            yield return (0, highest);
        }

        foreach (var completion in _result.Completions)
        {
            var product = _definitions.Products[completion.ProductId];
            if (completion.BuildingId is int building)
            {
                levels[building] = (product.Id, product.FactionWideLevel && !product.IsExtractor ? Highest(product.Id) : 0);
            }
            else if (product.IsBuilding)
            {
                int target = targets[completion.OrderId], level = levels[target].Level + 1;
                foreach (int id in levels.Keys.ToArray())
                {
                    if (id == target || product.FactionWideLevel && levels[id].DefinitionId == product.Id)
                    {
                        levels[id] = (levels[id].DefinitionId, level);
                    }
                }
            }
            else
            {
                continue;
            }

            int next = Selected();
            if (next <= highest)
            {
                continue;
            }

            yield return (completion.Tick, next - highest);
            highest = next;
        }
    }

    /// <summary>Gets the value of one copy.</summary>
    private double Price(int id, EconomyValuation valuation) => valuation == EconomyValuation.Cost ? _definitions.Products[id].Cost : 1;
}
