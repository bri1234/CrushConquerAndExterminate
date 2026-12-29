using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.BuildPlanner;

/// <summary>
/// Plans a camp build-up for relative priorities of early defense, early attack and income.
/// </summary>
/// <remarks>
/// Candidates are assembled from a few parameters (<see cref="PlanCandidate"/>): an economic backbone
/// in the order of return per resource, plus a defense and an attack package inserted at a position of
/// the backbone. Each candidate is simulated in every scenario and rated on three axes. The planner
/// first searches the best value of each axis on its own; these references normalize the axes, so a
/// priority means the same share of what is reachable at any starting money or oil layout. It then
/// searches the candidate that best matches the priorities (<see cref="PlanSelection"/>) by a coordinate
/// search: one parameter at a time takes its best value, until a pass over all parameters changes nothing.
/// <para>
/// The references depend only on the scenarios, so one planner instance computes them once and reuses
/// them, together with every simulated candidate, for further priorities. The search runs in portions
/// through <see cref="Start"/>, so that a game host can spread it over several decisions.
/// </para>
/// </remarks>
public sealed class BuildOrderPlanner
{
    private readonly BuildPlannerOptions _options;
    private readonly CandidateBuilder _builder;
    private readonly PlanAssessment _assessment;
    private readonly Dictionary<PlanCandidate, string> _keys = [];
    private readonly Dictionary<string, (BuildOrderStrategy Strategy, PlanAxes Axes)> _results = [];
    private (PlanAxes Values, PlanCandidate[] Candidates)? _references;
    private int _evaluations;

    /// <summary>Checks the scenarios, which must agree in their initial buildings, units and technology limit.</summary>
    public BuildOrderPlanner(EconomyDefinitions definitions, IReadOnlyList<EconomyScenario> scenarios, BuildPlannerOptions? options = null)
    {
        _options = options ?? new BuildPlannerOptions();
        foreach (var scenario in scenarios)
        {
            scenario.Validate(definitions);
        }

        var (catalog, initial) = new EconomySearchConfiguration { Scenarios = [.. scenarios] }.BuildOrderBase(definitions);
        _builder = new CandidateBuilder(catalog, initial, _options);
        _assessment = new PlanAssessment(definitions, scenarios, _options.EarlyHorizonTicks);
    }

    /// <summary>Gets the number of candidates simulated so far.</summary>
    public int Evaluations => _evaluations;

    /// <summary>
    /// Gets the build order to use when no plan is available: the economic backbone without packages.
    /// It needs no simulation.
    /// </summary>
    public BuildOrderStrategy Fallback() => _builder.Build(new PlanCandidate());

    /// <summary>Plans a build order in one call.</summary>
    public BuildPlan Plan(StrategyPriorities priorities, CancellationToken cancellationToken = default)
    {
        var job = Start(priorities, cancellationToken);
        job.Advance(int.MaxValue);
        return job.Result!;
    }

    /// <summary>
    /// Starts a plan that is computed in portions by <see cref="BuildPlanningJob.Advance"/>. The jobs of
    /// one planner share its cache, so only one of them may run at a time. A job cancelled by its token
    /// leaves the planner usable for further plans.
    /// </summary>
    public BuildPlanningJob Start(StrategyPriorities priorities, CancellationToken cancellationToken = default) =>
        new(Search(priorities.Normalized(), cancellationToken));

    /// <summary>
    /// Runs the whole planning as an iterator that yields null after every simulated candidate and the
    /// plan as its last element.
    /// </summary>
    private IEnumerable<BuildPlan?> Search(PlanAxes priorities, CancellationToken cancellationToken)
    {
        var infinite = double.PositiveInfinity;
        if (_references is null)
        {
            var economy = new Best();
            foreach (var step in Descend(new PlanCandidate(), PlanParameters.Economy, new(1, 0, 0), new(1, infinite, infinite), economy, cancellationToken))
            {
                yield return step;
            }

            double income = Axes(economy.Candidate).Economy;
            var defense = new Best();
            var defenseStart = economy.Candidate with { TowerCount = _options.MaximumTowers };
            foreach (var step in Descend(defenseStart, PlanParameters.Defense, new(0, 1, 0), new(income, 1, infinite), defense, cancellationToken))
            {
                yield return step;
            }

            var attack = new Best();
            var attackStart = economy.Candidate with { AttackValueLevel = _options.MaximumAttackValueLevel / 2 };
            var attackReferences = new PlanAxes(income, Axes(defense.Candidate).Defense, 1);
            foreach (var step in Descend(attackStart, PlanParameters.Attack, new(0, 0, 1), attackReferences, attack, cancellationToken))
            {
                yield return step;
            }

            _references = (new(income, Axes(defense.Candidate).Defense, Axes(attack.Candidate).Attack),
                [economy.Candidate, defense.Candidate, attack.Candidate]);
        }

        var (references, candidates) = _references.Value;
        var best = new Best();
        foreach (var start in Starts(candidates))
        {
            foreach (var step in Rate(start, priorities, references, best, cancellationToken))
            {
                yield return step;
            }
        }

        foreach (var step in Descend(best.Candidate, PlanParameters.All, priorities, references, best, cancellationToken))
        {
            yield return step;
        }

        var (strategy, axes) = _results[_keys[best.Candidate]];
        yield return new BuildPlan(strategy, best.Candidate, axes, references, priorities, best.Score, _evaluations);
    }

    /// <summary>
    /// Lists the start candidates of the search for given priorities: the best candidate of each axis,
    /// and the economy's backbone with the defense package, the attack package, both, and both at half
    /// size. The mixes give every axis a positive value, which the weakest-axis rating needs to find a
    /// direction.
    /// </summary>
    private static IEnumerable<PlanCandidate> Starts(PlanCandidate[] references)
    {
        var (economy, defense, attack) = (references[0], references[1], references[2]);
        PlanCandidate WithDefense(PlanCandidate candidate, int count) => candidate with
        {
            TowerIndex = defense.TowerIndex, TowerCount = count, TowerPosition = defense.TowerPosition,
        };
        PlanCandidate WithAttack(PlanCandidate candidate, int level) => candidate with
        {
            AttackUnitIndex = attack.AttackUnitIndex, AttackValueLevel = level,
            AttackFactories = attack.AttackFactories, AttackPosition = attack.AttackPosition,
        };
        int towers = defense.TowerCount, value = attack.AttackValueLevel;
        return
        [
            economy, defense, attack,
            WithDefense(economy, towers), WithAttack(economy, value),
            WithAttack(WithDefense(economy, towers), value),
            WithAttack(WithDefense(economy, (towers + 1) / 2), (value + 1) / 2),
        ];
    }

    /// <summary>
    /// Coordinate search from a start candidate over the given parameters: each parameter in turn takes
    /// the value that rates best, ties keeping the current value; passes repeat until one changes nothing,
    /// up to <see cref="BuildPlannerOptions.MaximumSweeps"/>. The best candidate is left in <paramref name="best"/>.
    /// </summary>
    private IEnumerable<BuildPlan?> Descend(PlanCandidate start, IReadOnlyList<PlanParameter> parameters, PlanAxes priorities,
        PlanAxes references, Best best, CancellationToken cancellationToken)
    {
        foreach (var step in Rate(start, priorities, references, best, cancellationToken))
        {
            yield return step;
        }

        for (int sweep = 0; sweep < _options.MaximumSweeps; sweep++)
        {
            var before = best.Candidate;
            foreach (var parameter in parameters)
            {
                var current = best.Candidate;
                foreach (var neighbor in PlanParameters.Neighbors(current, parameter, _options))
                {
                    if (_evaluations >= _options.MaximumEvaluations)
                    {
                        yield break;
                    }

                    foreach (var step in Rate(neighbor, priorities, references, best, cancellationToken))
                    {
                        yield return step;
                    }
                }
            }

            if (best.Candidate == before)
            {
                break;
            }
        }
    }

    /// <summary>Rates a candidate, simulating it unless an equal build order was simulated before, and keeps it when it rates better.</summary>
    private IEnumerable<BuildPlan?> Rate(PlanCandidate candidate, PlanAxes priorities, PlanAxes references, Best best,
        CancellationToken cancellationToken)
    {
        if (!_keys.TryGetValue(candidate, out string? key))
        {
            var strategy = _builder.Build(candidate);
            key = Key(strategy);
            bool simulate = !_results.ContainsKey(key);
            if (simulate)
            {
                // Store only complete results, so a cancelled simulation leaves the cache consistent.
                _results[key] = (strategy, _assessment.Assess(strategy, cancellationToken));
                _evaluations++;
            }

            _keys[candidate] = key;
            if (simulate)
            {
                yield return null;
            }
        }

        double score = PlanSelection.Score(_results[key].Axes, priorities, references, _options.Epsilon);
        if (best.Candidate is null || score > best.Score)
        {
            best.Candidate = candidate;
            best.Score = score;
        }
    }

    /// <summary>Gets the measured axes of a rated candidate.</summary>
    private PlanAxes Axes(PlanCandidate candidate) => _results[_keys[candidate]].Axes;

    /// <summary>Identifies a normalized build order, so that equal build orders are simulated once.</summary>
    private static string Key(BuildOrderStrategy strategy) => $"{strategy.Credit}/{strategy.MaxOrdersPerProducer}:" +
        string.Join(',', strategy.Steps.Select(s => $"{(int)s.Kind}.{s.Value}.{s.TargetCount}.{s.Buildings}"));

    /// <summary>The best candidate of a search and its score.</summary>
    private sealed class Best
    {
        /// <summary>The best candidate so far; set by the first rating.</summary>
        public PlanCandidate Candidate { get; set; } = null!;

        /// <summary>The score of the best candidate.</summary>
        public double Score
        {
            get; set;
        }
    }
}
