namespace GameAi.EconomyModel;

/// <summary>Deterministic, engine-independent episodes using the shared decision contract and economic simulator.</summary>
/// <remarks>
/// Use one environment and policy instance per worker. Definitions may be shared when their rules are pure.
/// Actions are applied synchronously: accepted work immediately appears in observations, so no pending ledger
/// or deferred feedback is needed. Reusing an intent ID returns its original outcome without executing it again.
/// </remarks>
public sealed class EconomyTrainingEnvironment
{
    private readonly EconomyDefinitions _definitions;
    private readonly int _maximumActions;
    private readonly Dictionary<Guid, (EconomyActionIntent Intent, EconomyActionFeedback Feedback)> _attempts = [];
    private EconomySimulation? _simulation;
    private EconomyScenario? _scenario;
    private EconomyObjective? _objective;
    private EconomyDecisionContext? _current;
    private bool _faulted;

    /// <summary>Gets the current detached policy input after an episode has been started.</summary>
    public EconomyDecisionContext Current => _current ?? throw new InvalidOperationException("Call Reset before accessing an episode.");

    /// <summary>Gets whether the current episode reached its time limit.</summary>
    public bool IsFinished => _scenario is not null && Current.Observation.Tick >= _scenario.MaximumTicks;

    /// <summary>Creates a reusable host without starting an episode or sharing mutable simulation state.</summary>
    public EconomyTrainingEnvironment(EconomyDefinitions definitions, int maximumActions = 32)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumActions);
        _definitions = definitions;
        _maximumActions = maximumActions;
    }

    /// <summary>Starts a fresh episode at tick zero and copies caller-owned scenario and objective collections.</summary>
    /// <remarks>The optional objective is trainer-only and never becomes part of the policy input.</remarks>
    public EconomyTrainingStep Reset(EconomyScenario scenario, EconomyDemand demand, EconomyConstraints constraints,
        EconomyObjective? objective = null)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        var captured = scenario with
        {
            Buildings = scenario.Buildings.ToArray(),
            Units = new(scenario.Units),
            Sources = scenario.Sources.ToArray(),
        };
        var capturedObjective = objective is null ? null : objective with
        {
            Requirements = objective.Requirements.ToArray(),
            Terms = objective.Terms.ToArray(),
        };
        capturedObjective?.Validate(_definitions);
        capturedObjective?.ValidateDeadlines(captured);
        var simulation = new EconomySimulation(_definitions, captured);
        var context = new EconomyDecisionContext(simulation.Snapshot(), _definitions,
            new(captured.MaximumTechnologyLevel, captured.DecisionIntervalTicks, _maximumActions), demand, constraints);

        _simulation = simulation;
        _scenario = captured;
        _objective = capturedObjective;
        _current = context;
        _attempts.Clear();
        _faulted = false;
        return new(context, 0, Fulfillment(context), false);
    }

    /// <summary>Replaces the complete demand and constraints at the current tick without advancing or awarding reward.</summary>
    /// <remarks>Accepted orders remain in progress. The next reward measures only changes under the new demand.</remarks>
    public EconomyDecisionContext SetDemand(EconomyDemand demand, EconomyConstraints constraints)
    {
        EnsureActive();
        _current = new(Current.Observation, _definitions, Current.Rules, demand, constraints, feedback: Current.Feedback);
        return _current;
    }

    /// <summary>Executes intents in order and advances by one decision interval, clipping the final step to the time limit.</summary>
    /// <remarks>
    /// Invalid references, unavailable commands and insufficient uncommitted resources produce Rejected feedback.
    /// An excessive action count or changed payload for a reused ID throws before any command is applied.
    /// Rejected IDs are also idempotent; retry with a new ID after conditions change. Cancellation before execution
    /// leaves the episode intact; interruption during execution requires Reset before continuing.
    /// </remarks>
    public EconomyTrainingStep Step(EconomyDecision decision, CancellationToken cancellationToken = default)
    {
        EnsureActive();
        ArgumentNullException.ThrowIfNull(decision);
        cancellationToken.ThrowIfCancellationRequested();
        if (decision.Actions.Count > _maximumActions)
        {
            throw new ArgumentException("Decision exceeds the action limit.", nameof(decision));
        }

        foreach (var intent in decision.Actions)
        {
            if (_attempts.TryGetValue(intent.Id, out var previous) && previous.Intent != intent)
            {
                throw new ArgumentException("An intent ID cannot change its payload within an episode.", nameof(decision));
            }
        }

        double before = Fulfillment(Current);
        var feedback = new List<EconomyActionFeedback>();
        try
        {
            foreach (var intent in decision.Actions)
            {
                if (_attempts.TryGetValue(intent.Id, out var previous))
                {
                    feedback.Add(previous.Feedback);
                    continue;
                }

                var outcome = Apply(intent);
                _attempts.Add(intent.Id, (intent, outcome));
                feedback.Add(outcome);
            }

            int nextTick = (int)Math.Min(_scenario!.MaximumTicks,
                (long)Current.Observation.Tick + Current.Rules.DecisionIntervalTicks);
            _simulation!.AdvanceTo(nextTick, cancellationToken);
            _current = CreateContext(feedback);
            double fulfillment = Fulfillment(Current);
            var result = IsFinished ? _simulation.Result() : null;
            EconomyObjectiveScore? score = result is null ? null : _objective?.Score([(_scenario, result)], _definitions);
            return new(Current, fulfillment - before, fulfillment, IsFinished, result, score);
        }
        catch
        {
            _faulted = true;
            throw;
        }
    }

    /// <summary>Checks one new intent against current commitments and applies it immediately when feasible.</summary>
    private EconomyActionFeedback Apply(EconomyActionIntent intent)
    {
        var context = CreateContext([]);
        try
        {
            context.ValidateDecision(new([intent]));
        }
        catch (ArgumentException exception)
        {
            return new(intent.Id, EconomyActionStatus.Rejected, exception.Message);
        }

        long cost = intent.Action.Kind switch
        {
            EconomyActionKind.Produce => (long)_definitions.Products[intent.Action.ProductId].Cost * intent.Action.Quantity,
            EconomyActionKind.Upgrade => _definitions.Upgrades[context.Observation.Buildings
                .Single(building => building.Id == intent.Action.ProducerId).Level].Cost,
            _ => 0,
        };
        if (!context.CanCommit(cost))
        {
            return new(intent.Id, EconomyActionStatus.Rejected, "Insufficient resources after outstanding costs and reserve.");
        }

        return _simulation!.Apply(intent.Action, out int orderId)
            ? new(intent.Id, EconomyActionStatus.Accepted, OrderId: orderId == 0 ? null : orderId)
            : new(intent.Id, EconomyActionStatus.Rejected, "Action is unavailable under the current simulation rules.");
    }

    /// <summary>Captures the current simulation state with unchanged policy demand and runtime constraints.</summary>
    private EconomyDecisionContext CreateContext(IEnumerable<EconomyActionFeedback> feedback) =>
        new(_simulation!.Snapshot(), _definitions, Current.Rules, Current.Demand, Current.Constraints, feedback: feedback);

    /// <summary>Measures completed desired totals equally; urgency and deadline preferences remain policy inputs.</summary>
    private static double Fulfillment(EconomyDecisionContext context)
    {
        if (context.Demand.Goals.Count == 0)
        {
            return 1;
        }

        double sum = 0;
        foreach (var goal in context.Demand.Goals)
        {
            var progress = context.GetProgress(goal.Id);
            sum += !progress.IsAvailable ? 0 : progress.Target == 0 ? 1 : Math.Min(1, (double)progress.Current / progress.Target);
        }
        return sum / context.Demand.Goals.Count;
    }

    /// <summary>Rejects use before reset, after the horizon, or after an interrupted transition.</summary>
    private void EnsureActive()
    {
        _ = Current;
        if (_faulted || IsFinished)
        {
            throw new InvalidOperationException("Call Reset to start a new episode before continuing.");
        }
    }
}
