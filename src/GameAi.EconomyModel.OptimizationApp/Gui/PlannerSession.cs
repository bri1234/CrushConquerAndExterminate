using GameAi.BuildPlanner;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>A plan of the build planner and its simulation in every selected scenario.</summary>
/// <param name="Plan">The chosen plan with its axes and references.</param>
/// <param name="Runs">One simulation of the plan's build order per scenario, in file order.</param>
internal sealed record PlannerOutcome(BuildPlan Plan, IReadOnlyList<SimulationOutcome> Runs);

/// <summary>
/// Runs the build planner in the background. The planner is kept while the faction and the scenario
/// files stay the same, so its references and simulated candidates make further plans fast.
/// </summary>
internal sealed class PlannerSession : IDisposable
{
    /// <summary>Simulations per portion of the planning job; cancellation is checked between portions.</summary>
    private const int Portion = 10;

    private Task<PlannerOutcome>? _task;
    private CancellationTokenSource? _cancellation;
    private (string Key, GameSpriteFaction Faction, EconomyDefinitions Definitions, EconomyScenario[] Scenarios, BuildOrderPlanner Planner)? _planner;
    private int _evaluations;

    /// <summary>Gets whether a plan is being computed or awaits completion handling on the UI thread.</summary>
    public bool IsBusy => _task is not null;

    /// <summary>Gets the user-facing lifecycle state.</summary>
    public string Status { get; private set; } = "Ready";

    /// <summary>Gets the message of the last failed plan, or null.</summary>
    public string? Error
    {
        get; private set;
    }

    /// <summary>Gets the last completed plan, or null.</summary>
    public PlannerOutcome? Outcome
    {
        get; private set;
    }

    /// <summary>Gets the number of candidates the planner has simulated, updated while it runs.</summary>
    public int Evaluations => Volatile.Read(ref _evaluations);

    /// <summary>Starts planning for a faction, one or two scenario files and the priorities.</summary>
    public void Start(GameSpriteFaction faction, IReadOnlyList<string> scenarioFiles, StrategyPriorities priorities)
    {
        if (IsBusy)
        {
            throw new InvalidOperationException("A plan is already being computed.");
        }

        Error = null;
        Status = "Planning";
        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        CancellationToken token = _cancellation.Token;
        var files = scenarioFiles.ToArray();
        _task = Task.Run(() => Run(faction, files, priorities, token));
    }

    /// <summary>Requests cancellation of the running plan.</summary>
    public void Stop()
    {
        if (IsBusy)
        {
            Status = "Stopping";
            _cancellation!.Cancel();
        }
    }

    /// <summary>Transfers a finished plan or its failure to the UI thread.</summary>
    public void Poll()
    {
        if (_task is not { IsCompleted: true } task)
        {
            return;
        }

        _task = null;
        try
        {
            Outcome = task.GetAwaiter().GetResult();
            Status = "Completed";
        }
        catch (OperationCanceledException) { Status = "Stopped"; }
        catch (Exception exception)
        {
            Status = "Error";
            Error = exception.Message;
        }
    }

    /// <summary>Plans on the worker thread and simulates the chosen build order in every scenario.</summary>
    private PlannerOutcome Run(GameSpriteFaction faction, string[] scenarioFiles, StrategyPriorities priorities, CancellationToken cancellationToken)
    {
        if (scenarioFiles.Length == 0)
        {
            throw new ArgumentException("Select at least one scenario.");
        }

        var texts = scenarioFiles.Select(File.ReadAllText).ToArray();
        string key = $"{faction}\n{string.Join("\n", texts)}";
        if (_planner?.Key != key)
        {
            var definitions = _planner?.Faction == faction ? _planner.Value.Definitions : GameEconomyDefinitions.Capture(faction);
            var scenarios = texts.Select(EconomyConfigurationFormat.ReadScenario).ToArray();
            _planner = (key, faction, definitions, scenarios, new BuildOrderPlanner(definitions, scenarios));
        }

        var (_, _, economyDefinitions, economyScenarios, planner) = _planner.Value;
        var job = planner.Start(priorities, cancellationToken);
        while (!job.Advance(Portion))
        {
            Volatile.Write(ref _evaluations, planner.Evaluations);
            cancellationToken.ThrowIfCancellationRequested();
        }

        Volatile.Write(ref _evaluations, planner.Evaluations);
        var plan = job.Result!;
        var runs = economyScenarios.Select(scenario =>
            SimulationSession.Simulate(faction, economyDefinitions, scenario, plan.Strategy, null, cancellationToken)).ToArray();
        return new PlannerOutcome(plan, runs);
    }

    /// <summary>Stops and awaits any remaining plan.</summary>
    public void Dispose()
    {
        _cancellation?.Cancel();
        try
        {
            _task?.Wait();
        }
        catch (AggregateException) { }
        _cancellation?.Dispose();
    }
}
