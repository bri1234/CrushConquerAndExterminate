using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Strategy;

/// <summary>Selects current target packages with periodic evaluation, hysteresis and emergency overrides.</summary>
public sealed partial class StrategyController(IStrategyPolicy? policy = null)
{
    /// <summary>Optionally selects a legal alternative for a matched offline trial.</summary>
    public Func<StrategyObservation, EconomyDefinitions, IReadOnlyList<StrategyPlan>, int, int>? DecisionOverride { get; set; }

    /// <summary>Seconds between routine strategy evaluations.</summary>
    public const int EvaluationIntervalSeconds = 10;
    /// <summary>Minimum duration of a feasible nonemergency strategy before an ordinary switch.</summary>
    public const int MinimumHoldSeconds = 30;
    private const double SwitchMargin = 10;
    private readonly IStrategyPolicy _policy = policy ?? new ReferenceStrategyPolicy();
    private int _lastEvaluationTick = -1;

    /// <summary>Gets the latest complete target package.</summary>
    public StrategyPlan? Current { get; private set; }

    /// <summary>Gets when the current strategy kind was selected.</summary>
    public int StrategySinceTick { get; private set; }

    /// <summary>Gets changes of strategy kind after the initial selection.</summary>
    public int SwitchCount { get; private set; }

    /// <summary>Gets actual ranking evaluations, excluding quantity refreshes during a held strategy.</summary>
    public int EvaluationCount { get; private set; }

    /// <summary>Gets the active scorer's type for diagnostics.</summary>
    public string PolicyName => _policy.GetType().Name;

    /// <summary>Gets valid alternatives from the latest observation, including continuation when still feasible.</summary>
    public IReadOnlyList<StrategyPlan> Candidates { get; private set; } = [];

    /// <summary>Gets scores from the last actual policy evaluation; held decisions do not rescore candidates.</summary>
    public IReadOnlyDictionary<StrategyKind, double> LastScores { get; private set; } = new Dictionary<StrategyKind, double>();

    /// <summary>Gets the observation tick associated with the recorded rankings.</summary>
    public int LastEvaluationTick => _lastEvaluationTick;

    /// <summary>Refreshes totals and permissions, evaluating switches periodically or immediately during emergencies.</summary>
    public StrategyPlan Decide(StrategyObservation observation, EconomyDefinitions definitions)
    {
        Candidates = StrategyCandidates.Create(observation, definitions);
        var continuation = Candidates.FirstOrDefault(candidate => candidate.Kind == Current?.Kind);
        bool emergency = Candidates.Any(candidate => candidate.IsEmergency);
        bool evaluate = Current is null || continuation is null || emergency ||
            observation.Economy.Tick - _lastEvaluationTick >= EvaluationIntervalSeconds * definitions.TicksPerSecond;
        StrategyPlan selected = continuation ?? Candidates[0];
        if (evaluate)
        {
            EvaluationCount++;
            _lastEvaluationTick = observation.Economy.Tick;
            LastScores = Candidates.ToDictionary(candidate => candidate.Kind, Score);
            selected = Candidates.OrderByDescending(candidate => LastScores[candidate.Kind]).ThenBy(candidate => candidate.Kind).First();
            if (continuation is not null && selected.Kind != continuation.Kind && !emergency &&
                (observation.Economy.Tick - StrategySinceTick < MinimumHoldSeconds * definitions.TicksPerSecond ||
                    LastScores[selected.Kind] < LastScores[continuation.Kind] + SwitchMargin))
            {
                selected = continuation;
            }
        }

        if (evaluate && !emergency && DecisionOverride is not null &&
            (Current is null || observation.Economy.Tick - StrategySinceTick >= MinimumHoldSeconds * definitions.TicksPerSecond))
        {
            int index = Enumerable.Range(0, Candidates.Count).First(i => Candidates[i].Kind == selected.Kind);
            selected = Candidates[DecisionOverride(observation, definitions, Candidates, index)];
        }

        if (Current?.Kind != selected.Kind)
        {
            if (Current is not null)
            {
                SwitchCount++;
            }
            StrategySinceTick = observation.Economy.Tick;
        }
        else
        {
            selected = PreserveDeadlines(selected, Current, observation.Economy.Tick, definitions.TicksPerSecond);
        }
        Current = selected;
        return selected;

        /// <summary>Rejects invalid learned or reference scores before publishing an output.</summary>
        double Score(StrategyPlan candidate)
        {
            double value = _policy.Score(observation, definitions, candidate);
            return double.IsFinite(value) ? value : throw new InvalidOperationException("Strategy scores must be finite.");
        }
    }

    /// <summary>Maintains absolute deadlines while refreshing one strategy's totals, avoiding endlessly postponed requests.</summary>
    private static StrategyPlan PreserveDeadlines(StrategyPlan selected, StrategyPlan? previous, int tick, int ticksPerSecond)
    {
        var goals = selected.Demand.Goals.Select(goal =>
        {
            var old = previous?.Demand.Goals.FirstOrDefault(candidate => candidate.Id == goal.Id && candidate.Priority == goal.Priority);
            return old?.DeadlineTick is int deadline && tick < (long)deadline + 30 * ticksPerSecond
                ? goal with { DeadlineTick = deadline } : goal;
        });
        return new(selected.Kind, new(goals, selected.Demand.Capacity), selected.ResourceReserve,
            selected.AllowedExpansionSourceIds, selected.IsEmergency, selected.Reason);
    }
}
