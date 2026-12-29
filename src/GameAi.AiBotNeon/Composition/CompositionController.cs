using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Composition;

/// <summary>Ranks absolute composition totals while retaining commitments and non-resetting goal deadlines.</summary>
public sealed partial class CompositionController(NeuralCompositionModel model)
{
    /// <summary>Optionally selects a legal alternative for a matched offline trial.</summary>
    public Func<IReadOnlyList<CompositionChoice>, int, int>? DecisionOverride { get; set; }

    /// <summary>Allows a fresh attempt after an expired target has spent thirty seconds withdrawn.</summary>
    public const int RetrySeconds = 30;
    private readonly Dictionary<int, int> _deadlines = [];
    private readonly Dictionary<int, int> _deadlineTargets = [];
    private CompositionChoice? _target;
    private int _nextEvaluation;
    private int _since;
    public IReadOnlyList<CompositionChoice> Candidates { get; private set; } = [];
    public IReadOnlyList<double> Scores { get; private set; } = [];
    public CompositionChoice? Current { get; private set; }
    public int EvaluationCount { get; private set; }
    /// <summary>Explicit offline teacher only; ordinary players always use the neural scorer.</summary>
    public Func<StrategyObservation, IReadOnlyList<CompositionChoice>, int>? TrainingPolicy { get; set; }
    /// <summary>Observes detached candidates without acquiring control of gameplay.</summary>
    public Action<StrategyObservation, IReadOnlyList<CompositionChoice>, int>? DecisionObserver { get; set; }

    /// <summary>Updates the army part of a package, preserving all nonmilitary goals and accepted queues.</summary>
    public StrategyPlan Decide(StrategyObservation observation, EconomyDefinitions definitions, StrategyPlan package)
    {
        foreach (var (product, count) in _deadlineTargets.ToArray())
            if (observation.Economy.UnitCount(product) >= count ||
                observation.Economy.Tick >= (long)_deadlines[product] + RetrySeconds * definitions.TicksPerSecond)
            {
                _deadlines.Remove(product);
                _deadlineTargets.Remove(product);
            }

        Candidates = CompositionCandidates.Create(observation, definitions, package, _target, _deadlines, model.Motorized);
        var retained = Current is null ? null : Candidates.FirstOrDefault(choice => choice.Action == Current.Action);
        bool emergency = package.IsEmergency || observation.RecentUnitLosses >= 3;
        if (retained is not null && !emergency && observation.Economy.Tick < _nextEvaluation)
        {
            Current = retained;
            RememberDeadlines(retained);
            return retained.Plan;
        }

        Scores = Candidates.Select(choice => model.Score(choice.Features)).ToArray();
        int selected = TrainingPolicy?.Invoke(observation, Candidates) ?? Enumerable.Range(0, Scores.Count).MaxBy(index => Scores[index]);
        if (selected < 0 || selected >= Candidates.Count) throw new InvalidOperationException("Invalid composition selection.");
        var choice = Candidates[selected];

        // At evaluation, losses and invalid/unfunded plans bypass the ordinary target hold.
        var continuation = Candidates.FirstOrDefault(candidate => candidate.Action == CompositionAction.Continue);
        if (TrainingPolicy is null && continuation is not null && choice.Action != CompositionAction.Replenish &&
            !emergency && observation.RecentUnitLosses == 0 && observation.Economy.Tick - _since < 30 * definitions.TicksPerSecond &&
            !choice.SameArmy(continuation))
        {
            selected = Enumerable.Range(0, Candidates.Count).First(index => ReferenceEquals(Candidates[index], continuation));
            choice = continuation;
        }

        if (!emergency && DecisionOverride is not null)
        {
            selected = DecisionOverride(Candidates, selected);
            choice = Candidates[selected];
        }

        if (choice.Action != CompositionAction.Wait && (_target is null || !choice.SameArmy(_target)))
            _since = observation.Economy.Tick;
        if (choice.Action != CompositionAction.Wait) _target = choice;
        Current = choice;
        RememberDeadlines(choice);

        _nextEvaluation = observation.Economy.Tick + 10 * definitions.TicksPerSecond;
        EvaluationCount++;
        DecisionObserver?.Invoke(observation, Candidates, selected);
        return choice.Plan;
    }

    /// <summary>Keeps the first deadline across package changes and quantity refreshes; completion permits a new loss episode.</summary>
    private void RememberDeadlines(CompositionChoice choice)
    {
        foreach (var goal in choice.Plan.Demand.Goals.OfType<EconomyUnitGoal>())
            if (goal.DeadlineTick is int deadline)
            {
                _deadlines.TryAdd(goal.ProductId, deadline);
                _deadlineTargets[goal.ProductId] = goal.Count;
            }
    }
}
