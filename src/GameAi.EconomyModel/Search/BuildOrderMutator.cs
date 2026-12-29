using GameAi.BuildOrder;
using Operation = GameAi.EconomyModel.BuildOrderMutationOperation;

namespace GameAi.EconomyModel;

/// <summary>
/// Creates changed copies and crossovers of build orders for the search. Every result is normalized and
/// cut to the maximum number of steps, so mutations never produce an invalid strategy. Operations are
/// chosen by their recorded success, see <see cref="Record"/>. The random sequence is supplied by the
/// caller, so that one seed determines a whole search.
/// </summary>
public sealed class BuildOrderMutator
{
    /// <summary>Mean number of operations applied in addition to the first one.</summary>
    private const double ExtraOperations = 0.5;

    /// <summary>Largest distance by which <see cref="Neighbours"/> moves an entry; distance one is a swap.</summary>
    private const int MoveDistance = 3;

    /// <summary>Share of the operation choices that ignores the recorded success, so that no operation dies out.</summary>
    private const double UniformShare = 0.2;

    private static readonly Operation[] Operations = Enum.GetValues<Operation>();

    private readonly BuildOrderSearchSettings _settings;
    private readonly BuildOrderCatalog _catalog;
    private readonly BuildOrderInitialState _initial;
    private readonly Random _random;
    private readonly IReadOnlyList<BuildStep> _tokens;
    private readonly int[] _units;
    private readonly int[] _attempts = new int[Operations.Length];
    private readonly int[] _successes = new int[Operations.Length];

    /// <summary>Checks the settings and resolves their tokens against the catalog and initial state.</summary>
    public BuildOrderMutator(BuildOrderSearchSettings settings, BuildOrderCatalog catalog, BuildOrderInitialState initial, Random random)
    {
        _settings = settings;
        _catalog = catalog;
        _initial = initial;
        _random = random;
        _tokens = settings.Resolve(catalog, initial);
        _units = _tokens.Where(t => t.Kind == BuildStepKind.Unit).Select(t => t.Value).Distinct().ToArray();
    }

    /// <summary>
    /// Normalizes a build order and cuts steps at the end until at most the maximum number of steps
    /// remains. Only prerequisites of sustained units can exceed a very small maximum.
    /// </summary>
    public BuildOrderStrategy Normalize(BuildOrderStrategy strategy)
    {
        var normalized = BuildOrderNormalizer.Normalize(strategy, _catalog, _initial);
        for (int keep = _settings.MaximumSteps; StepCount(normalized) > _settings.MaximumSteps && keep >= 0; keep--)
        {
            normalized = BuildOrderNormalizer.Normalize(new(Cut(normalized.Steps, keep), normalized.Sustain, normalized.Credit,
                normalized.MaxOrdersPerProducer), _catalog, _initial);
        }

        return normalized;
    }

    /// <summary>Applies one operation and, with a Poisson-distributed probability, further ones, then normalizes the result.</summary>
    public BuildOrderMutation Mutate(BuildOrderStrategy parent)
    {
        var draft = new Draft(parent);
        var applied = new List<Operation>();
        for (int count = 1 + Poisson(ExtraOperations); count > 0; count--)
        {
            Operation operation;
            do
            {
                operation = Choose();
            }
            while (!Apply(draft, operation));
            applied.Add(operation);
        }
        return new(Normalize(new(draft.Steps, draft.Sustain, draft.Credit, draft.Limit)), applied);
    }

    /// <summary>
    /// Records whether a mutation succeeded. An operation is chosen with a probability proportional to
    /// (successes + 1) / (attempts + 1), mixed with a uniform choice of <see cref="UniformShare"/>.
    /// </summary>
    public void Record(BuildOrderMutation mutation, bool success)
    {
        foreach (var operation in mutation.Operations)
        {
            _attempts[(int)operation]++;
            if (success)
            {
                _successes[(int)operation]++;
            }
        }
    }

    /// <summary>
    /// Joins the steps of the first build order before a random cut with the steps of the second after an
    /// independent random cut; the sustained units, the initial credit and the initial limit each come from
    /// a random parent. The result is normalized, which inserts missing prerequisites.
    /// </summary>
    public BuildOrderStrategy Crossover(BuildOrderStrategy first, BuildOrderStrategy second)
    {
        var head = first.Steps.Take(_random.Next(first.Steps.Count + 1));
        var tail = second.Steps.Skip(_random.Next(second.Steps.Count + 1));
        var sustain = _random.Next(2) == 0 ? first.Sustain : second.Sustain;
        int credit = _random.Next(2) == 0 ? first.Credit : second.Credit;
        int limit = _random.Next(2) == 0 ? first.MaxOrdersPerProducer : second.MaxOrdersPerProducer;
        return Normalize(new(head.Concat(tail), sustain, credit, limit));
    }

    /// <summary>
    /// Lists every build order that differs by one change, normalized and in a fixed order: deletions of
    /// entries and sustained units first, then neighbour swaps, moves by two to <see cref="MoveDistance"/>
    /// positions, parameter changes by one step and changes of upgrade levels and building counts by one.
    /// </summary>
    public IReadOnlyList<BuildOrderStrategy> Neighbours(BuildOrderStrategy strategy)
    {
        var steps = strategy.Steps;
        var result = new List<BuildOrderStrategy>();
        void Add(IEnumerable<BuildStep> changed, IEnumerable<int>? sustain = null, int? credit = null, int? limit = null) =>
            result.Add(Normalize(new(changed, sustain ?? strategy.Sustain, credit ?? strategy.Credit, limit ?? strategy.MaxOrdersPerProducer)));
        for (int i = 0; i < steps.Count; i++)
        {
            Add(steps.Where((_, j) => j != i));
        }

        for (int i = 0; i < strategy.Sustain.Count; i++)
        {
            Add(steps, strategy.Sustain.Where((_, j) => j != i));
        }

        for (int i = 0; i + 1 < steps.Count; i++)
        {
            var swapped = steps.ToList();
            (swapped[i], swapped[i + 1]) = (swapped[i + 1], swapped[i]);
            Add(swapped);
        }
        for (int i = 0; i < steps.Count; i++)
        {
            for (int distance = 2; distance <= MoveDistance; distance++)
            {
                foreach (int target in new[] { i - distance, i + distance })
                {
                    if (target < 0 || target >= steps.Count)
                    {
                        continue;
                    }

                    var moved = steps.ToList();
                    moved.RemoveAt(i);
                    moved.Insert(target, steps[i]);
                    Add(moved);
                }
            }
        }

        for (int i = 0; i < steps.Count; i++)
        {
            foreach (int value in Adjacent(steps[i]))
            {
                var changed = steps.ToList();
                changed[i] = steps[i] with
                {
                    Value = value
                };
                Add(changed);
            }
        }

        for (int i = 0; i < steps.Count; i++)
        {
            if (steps[i].Kind != BuildStepKind.Upgrade || steps[i].TargetCount == 0)
            {
                continue;
            }

            var upgrades = AdjacentCounts(steps[i].TargetCount).Select(level => steps[i] with { TargetCount = level })
                .Concat(AdjacentCounts(steps[i].Buildings).Select(buildings => steps[i] with { Buildings = buildings }));
            foreach (var upgrade in upgrades)
            {
                var changed = steps.ToList();
                changed[i] = upgrade;
                Add(changed);
            }
        }
        foreach (int credit in Adjacent(new(BuildStepKind.Credit, strategy.Credit)))
        {
            Add(steps, credit: credit);
        }

        foreach (int limit in Adjacent(new(BuildStepKind.Limit, strategy.MaxOrdersPerProducer)))
        {
            Add(steps, limit: limit);
        }

        return result;
    }

    /// <summary>Applies one operation; returns false when it does not apply to the draft, so that another is chosen.</summary>
    private bool Apply(Draft draft, Operation operation)
    {
        var steps = draft.Steps;
        var sustain = draft.Sustain;
        switch (operation)
        {
            case Operation.InsertStep:
                steps.Insert(_random.Next(steps.Count + 1), _tokens[_random.Next(_tokens.Count)]);
                return true;
            case Operation.DeleteEntry:
                if (steps.Count == 0)
                {
                    return false;
                }

                steps.RemoveAt(_random.Next(steps.Count));
                return true;
            case Operation.DuplicateStep:
                var stepIndices = Indices(steps, e => e.IsStep);
                if (stepIndices.Length == 0)
                {
                    return false;
                }

                int duplicated = stepIndices[_random.Next(stepIndices.Length)];
                steps.Insert(duplicated + 1, steps[duplicated] with
                {
                    TargetCount = 0
                });
                return true;
            case Operation.SwapNeighbours:
                if (steps.Count < 2)
                {
                    return false;
                }

                int first = _random.Next(steps.Count - 1);
                (steps[first], steps[first + 1]) = (steps[first + 1], steps[first]);
                return true;
            case Operation.MoveEntry:
                if (steps.Count < 2)
                {
                    return false;
                }

                int from = _random.Next(steps.Count);
                var moved = steps[from];
                steps.RemoveAt(from);
                steps.Insert(_random.Next(steps.Count + 1), moved);
                return true;
            case Operation.InsertWait:
                steps.Insert(_random.Next(steps.Count + 1), new(BuildStepKind.Wait, 0));
                return true;
            case Operation.InsertCredit:
                if (_settings.CreditStep == 0)
                {
                    return false;
                }

                int creditAt = _random.Next(steps.Count + 1);
                steps.Insert(creditAt, new(BuildStepKind.Credit, ChangeCredit(InEffect(draft, creditAt, BuildStepKind.Credit))));
                return true;
            case Operation.InsertLimit:
                int limitAt = _random.Next(steps.Count + 1);
                steps.Insert(limitAt, new(BuildStepKind.Limit, ChangeCount(InEffect(draft, limitAt, BuildStepKind.Limit))));
                return true;
            case Operation.ChangeParameter:
                var parameters = Indices(steps, e => e.Kind == BuildStepKind.Limit || e.Kind == BuildStepKind.Credit && _settings.CreditStep > 0);
                if (parameters.Length == 0)
                {
                    return false;
                }

                int changed = parameters[_random.Next(parameters.Length)];
                var entry = steps[changed];
                steps[changed] = entry with
                {
                    Value = entry.Kind == BuildStepKind.Credit ? ChangeCredit(entry.Value) : ChangeCount(entry.Value)
                };
                return true;
            case Operation.ChangeUpgrade:
                var upgrades = Indices(steps, e => e.Kind == BuildStepKind.Upgrade && e.TargetCount > 0);
                if (upgrades.Length == 0)
                {
                    return false;
                }

                int upgraded = upgrades[_random.Next(upgrades.Length)];
                var upgrade = steps[upgraded];
                steps[upgraded] = _random.Next(2) == 0 ? upgrade with
                {
                    TargetCount = ChangeCount(upgrade.TargetCount)
                }
                    : upgrade with
                    {
                        Buildings = ChangeCount(upgrade.Buildings)
                    };
                return true;
            case Operation.AddSustain:
                if (_units.Length == 0)
                {
                    return false;
                }

                sustain.Insert(_random.Next(sustain.Count + 1), _units[_random.Next(_units.Length)]);
                return true;
            case Operation.RemoveSustain:
                if (sustain.Count == 0)
                {
                    return false;
                }

                sustain.RemoveAt(_random.Next(sustain.Count));
                return true;
            case Operation.ReplaceSustain:
                if (sustain.Count == 0 || _units.Length == 0)
                {
                    return false;
                }

                sustain[_random.Next(sustain.Count)] = _units[_random.Next(_units.Length)];
                return true;
            case Operation.SwapSustain:
                if (sustain.Count < 2)
                {
                    return false;
                }

                int a = _random.Next(sustain.Count), b = (a + 1 + _random.Next(sustain.Count - 1)) % sustain.Count;
                (sustain[a], sustain[b]) = (sustain[b], sustain[a]);
                return true;
            case Operation.ChangeInitialCredit:
                if (_settings.CreditStep == 0)
                {
                    return false;
                }

                draft.Credit = ChangeCredit(draft.Credit);
                return true;
            case Operation.ChangeInitialLimit:
                draft.Limit = ChangeCount(draft.Limit);
                return true;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    /// <summary>Draws an operation by its recorded success rate, or uniformly with the probability <see cref="UniformShare"/>.</summary>
    private Operation Choose()
    {
        if (_random.NextDouble() < UniformShare)
        {
            return Operations[_random.Next(Operations.Length)];
        }

        double Rate(int i) => (_successes[i] + 1.0) / (_attempts[i] + 1.0);
        double remaining = _random.NextDouble() * Enumerable.Range(0, Operations.Length).Sum(Rate);
        for (int i = 0; i < Operations.Length - 1; i++)
        {
            if ((remaining -= Rate(i)) < 0)
            {
                return Operations[i];
            }
        }

        return Operations[^1];
    }

    /// <summary>Raises or lowers a credit by the step size.</summary>
    private int ChangeCredit(int credit) => checked(credit + (_random.Next(2) == 0 ? -_settings.CreditStep : _settings.CreditStep));

    /// <summary>Raises or lowers a producer limit, upgrade level or building count by one, keeping it at least one.</summary>
    private int ChangeCount(int count) => count == 1 || _random.Next(2) == 0 ? checked(count + 1) : count - 1;

    /// <summary>Gets the values one step below and above a parameter entry, keeping limits at least one; none for other entries.</summary>
    private int[] Adjacent(BuildStep entry) => entry.Kind switch
    {
        BuildStepKind.Credit when _settings.CreditStep > 0 => [checked(entry.Value - _settings.CreditStep), checked(entry.Value + _settings.CreditStep)],
        BuildStepKind.Limit => AdjacentCounts(entry.Value),
        _ => [],
    };

    /// <summary>Gets the counts one below and above a count, keeping it at least one.</summary>
    private static int[] AdjacentCounts(int count) => count > 1 ? [count - 1, checked(count + 1)] : [checked(count + 1)];

    /// <summary>Draws a Poisson-distributed count with Knuth's method.</summary>
    private int Poisson(double mean)
    {
        double limit = Math.Exp(-mean), product = _random.NextDouble();
        int count = 0;
        for (; product > limit; count++)
        {
            product *= _random.NextDouble();
        }

        return count;
    }

    /// <summary>Gets the credit or limit in effect at a position of the draft's step list.</summary>
    private static int InEffect(Draft draft, int position, BuildStepKind kind) =>
        draft.Steps.Take(position).Where(e => e.Kind == kind).Select(e => (int?)e.Value).LastOrDefault()
            ?? (kind == BuildStepKind.Credit ? draft.Credit : draft.Limit);

    /// <summary>Lists the positions of the entries that match a condition.</summary>
    private static int[] Indices(List<BuildStep> steps, Func<BuildStep, bool> match) =>
        steps.Select((entry, index) => (entry, index)).Where(p => match(p.entry)).Select(p => p.index).ToArray();

    /// <summary>Counts the steps of a build order, without Wait and parameter entries.</summary>
    private static int StepCount(BuildOrderStrategy strategy) => strategy.Steps.Count(e => e.IsStep);

    /// <summary>Keeps the entries before the step that would exceed the given number of steps.</summary>
    private static List<BuildStep> Cut(IReadOnlyList<BuildStep> steps, int keep)
    {
        int count = 0, end = 0;
        while (end < steps.Count && (!steps[end].IsStep || ++count <= keep))
        {
            end++;
        }

        return steps.Take(end).ToList();
    }

    /// <summary>Mutable copy of a build order while operations are applied.</summary>
    private sealed class Draft(BuildOrderStrategy strategy)
    {
        public List<BuildStep> Steps { get; } = strategy.Steps.ToList();
        public List<int> Sustain { get; } = strategy.Sustain.ToList();
        public int Credit { get; set; } = strategy.Credit;
        public int Limit { get; set; } = strategy.MaxOrdersPerProducer;
    }
}
