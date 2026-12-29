using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>A completed simulation and the definitions needed to label its events.</summary>
internal sealed record SimulationOutcome(GameSpriteFaction Faction, EconomyScenario Scenario, EconomyDefinitions Definitions,
    BuildOrderCatalog Catalog, EconomyResult Model, BuildOrderStrategy Strategy, IReadOnlyList<BuildStepProgress> Steps,
    IReadOnlyList<string> StepTokens, EconomyObjective? Objective, EconomyObjectiveScore? Score);

/// <summary>Runs a selected build order on a worker thread without blocking the ImGui window.</summary>
internal sealed class SimulationSession : IDisposable
{
    private Task<SimulationOutcome>? _task;
    private CancellationTokenSource? _cancellation;

    /// <summary>Gets whether a simulation is running or awaits completion handling.</summary>
    public bool IsBusy => _task is not null;

    /// <summary>Gets the state shown in the simulation tab.</summary>
    public string Status { get; private set; } = "Ready";

    /// <summary>Gets the last error message, if any.</summary>
    public string? Error
    {
        get; private set;
    }

    /// <summary>Gets the last successful run.</summary>
    public SimulationOutcome? Outcome
    {
        get; private set;
    }

    /// <summary>Starts a simulation from scenario and build-order files, optionally rated with a separate objective.</summary>
    public void Start(string scenarioFile, string strategyFile, GameSpriteFaction faction, string? objectiveFile = null)
    {
        if (IsBusy)
        {
            throw new InvalidOperationException("A simulation is already running.");
        }

        Outcome = null;
        Error = null;
        Status = "Running";
        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        CancellationToken token = _cancellation.Token;
        _task = Task.Run(() => Run(scenarioFile, strategyFile, faction, objectiveFile, token));
    }

    /// <summary>Requests cancellation of the current simulation.</summary>
    public void Stop()
    {
        if (!IsBusy)
        {
            return;
        }

        Status = "Stopping";
        _cancellation!.Cancel();
    }

    /// <summary>Transfers a completed result or error to the UI thread.</summary>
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

    /// <summary>Reads the selected files, simulates the faction's economy, and labels every listed step.</summary>
    private static SimulationOutcome Run(string scenarioFile, string strategyFile, GameSpriteFaction faction, string? objectiveFile,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var definitions = GameEconomyDefinitions.Capture(faction);
        var scenario = EconomyConfigurationFormat.ReadScenario(File.ReadAllText(scenarioFile));
        var objective = EconomyConfigurationFormat.ReadOptionalObjective(objectiveFile);
        scenario.Validate(definitions);
        if (objective is not null)
        {
            objective.Validate(definitions);
            objective.ValidateDeadlines(scenario);
        }

        var catalog = BuildOrderEconomyPolicy.Catalog(definitions, scenario.MaximumTechnologyLevel);
        var strategy = BuildOrderFormat.Read(File.ReadAllText(strategyFile), catalog);
        return Simulate(faction, definitions, scenario, strategy, objective, cancellationToken);
    }

    /// <summary>Runs a build order in a validated scenario and describes its steps; the objective, if any, scores the run.</summary>
    internal static SimulationOutcome Simulate(GameSpriteFaction faction, EconomyDefinitions definitions, EconomyScenario scenario,
        BuildOrderStrategy strategy, EconomyObjective? objective, CancellationToken cancellationToken)
    {
        var catalog = BuildOrderEconomyPolicy.Catalog(definitions, scenario.MaximumTechnologyLevel);
        var policy = new BuildOrderEconomyPolicy(strategy);
        var model = new EconomySimulation(definitions, scenario, policy).Run(cancellationToken);
        var normalized = policy.Normalized ?? throw new InvalidOperationException("The build order was not evaluated.");
        var steps = policy.Progress;
        var names = steps.Select(step => BuildOrderFormat.DescribeStep(step.Step, catalog)).ToArray();
        var score = objective?.Score([(scenario, model)], definitions);
        return new(faction, scenario, definitions, catalog, model, normalized, steps, names, objective, score);
    }

    /// <summary>Stops and awaits any remaining simulation.</summary>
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
