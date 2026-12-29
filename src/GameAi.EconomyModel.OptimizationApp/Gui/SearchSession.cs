using GameAi.EconomyModel.Game;
using System.Diagnostics;
using GameAi.BuildOrder;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Runs one build-order search in the background and transfers its progress to the UI thread.</summary>
internal sealed class SearchSession : IDisposable
{
    private readonly object _progressLock = new();
    private readonly List<BuildOrderSearchProgress> _history = [];
    private readonly Stopwatch _timer = new();
    private (GameSpriteFaction Faction, EconomyDefinitions Definitions)? _definitions;
    private Task<SearchOutcome>? _task;
    private CancellationTokenSource? _cancellation;

    /// <summary>Gets whether a search is still running or awaits completion handling on the UI thread.</summary>
    public bool IsBusy => _task is not null;
    /// <summary>Gets the user-facing lifecycle state.</summary>
    public string Status { get; private set; } = "Ready";
    /// <summary>Gets the message of the last failed search, or null.</summary>
    public string? Error
    {
        get; private set;
    }
    /// <summary>Gets the configured number of generations of the current search.</summary>
    public int Generations
    {
        get; private set;
    }
    /// <summary>Gets the progress of every generation so far, copied to the UI thread.</summary>
    public IReadOnlyList<BuildOrderSearchProgress> History { get; private set; } = [];
    /// <summary>Gets the completed or stopped search result, or null before any candidate was rated.</summary>
    public SearchOutcome? Outcome
    {
        get; private set;
    }
    /// <summary>Gets the wall time of the current or last search.</summary>
    public TimeSpan Elapsed => _timer.Elapsed;

    /// <summary>
    /// Starts a search for a faction with the given configuration and scenario files from the given start strategy files;
    /// without strategies the search starts from an empty build order. Game definitions are captured again only when the
    /// faction changes.
    /// </summary>
    public void Start(EconomySearchConfiguration configuration, GameSpriteFaction faction, IReadOnlyList<string> scenarioFiles,
        IReadOnlyList<string> strategyFiles)
    {
        if (IsBusy)
        {
            throw new InvalidOperationException("A search is already running.");
        }

        lock (_progressLock)
        {
            _history.Clear();
        }

        History = [];
        Outcome = null;
        Error = null;
        Generations = configuration.Search?.Generations ?? 0;
        Status = "Running";
        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        string[] files = strategyFiles.ToArray();
        string[] scenarios = scenarioFiles.ToArray();
        _timer.Restart();
        _task = Task.Run(() => Search(configuration, faction, scenarios, files, token));
    }

    /// <summary>Requests cancellation while retaining the last fully rated candidate.</summary>
    public void Stop()
    {
        if (!IsBusy)
        {
            return;
        }

        Status = "Stopping";
        _cancellation!.Cancel();
    }

    /// <summary>Copies the progress and observes a completed search on the UI thread.</summary>
    public void Poll()
    {
        lock (_progressLock)
        {
            History = _history.ToArray();
        }

        if (_task is not { IsCompleted: true } task)
        {
            return;
        }

        _task = null;
        _timer.Stop();
        try
        {
            Outcome = task.GetAwaiter().GetResult();
            Status = Outcome.IsPartial ? "Stopped" : "Completed";
        }
        catch (OperationCanceledException) { Status = "Stopped"; }
        catch (Exception exception)
        {
            Status = "Error";
            Error = exception.Message;
        }
    }

    /// <summary>Runs the search and keeps its best rated candidate if cancellation interrupts it.</summary>
    private SearchOutcome Search(EconomySearchConfiguration configuration, GameSpriteFaction faction, string[] scenarioFiles, string[] files,
        CancellationToken cancellationToken)
    {
        configuration = configuration with
        {
            Scenarios = EconomyConfigurationFormat.ReadScenarios(scenarioFiles)
        };
        if (_definitions?.Faction != faction)
        {
            _definitions = (faction, GameEconomyDefinitions.Capture(faction));
        }

        var definitions = _definitions.Value.Definitions;
        configuration.Validate(definitions);
        var catalog = configuration.BuildOrderBase(definitions).Catalog;
        BuildOrderStrategy[] starts = files.Length == 0 ? [new([], [], 0, 1)]
            : files.Select(path => BuildOrderFormat.Read(File.ReadAllText(path), catalog)).ToArray();
        BuildOrderSearchCheckpoint? latest = null;
        try
        {
            var result = BuildOrderSearch.Run(configuration, definitions, starts, Report, cancellationToken, value => latest = value);
            var runs = configuration.Scenarios.Select(scenario =>
            {
                var policy = new BuildOrderEconomyPolicy(result.Strategy);
                var model = new EconomySimulation(definitions, scenario, policy).Run(cancellationToken);
                return new ScenarioRun(scenario.Name, model, policy.Progress);
            }).ToArray();
            return CreateOutcome(faction, configuration, result, catalog, runs, false);
        }
        catch (OperationCanceledException) when (latest is not null)
        {
            BuildOrderSearchCheckpoint checkpoint = latest;
            BuildOrderSearchProgress[] history;
            lock (_progressLock)
            {
                history = _history.ToArray();
            }

            var result = new BuildOrderSearchResult(checkpoint.Strategy, checkpoint.Score, history,
                checkpoint.Evaluations, checkpoint.CacheHits);
            return CreateOutcome(faction, configuration, result, catalog, [], true);
        }
    }

    /// <summary>Formats a rated candidate for saving and adds scenario runs only when they finished.</summary>
    private static SearchOutcome CreateOutcome(GameSpriteFaction faction, EconomySearchConfiguration configuration,
        BuildOrderSearchResult result, BuildOrderCatalog catalog, IReadOnlyList<ScenarioRun> runs, bool isPartial)
    {
        string[] steps = result.Strategy.Steps.Select(step => BuildOrderFormat.DescribeStep(step, catalog)).ToArray();
        string[] sustain = result.Strategy.Sustain.Select(id => BuildOrderFormat.WriteToken(new(BuildStepKind.Unit, id), catalog)).ToArray();
        return new(faction, configuration, result, BuildOrderFormat.Write(result.Strategy, catalog), steps, sustain, runs, isPartial);
    }

    /// <summary>Receives the progress of one generation on the worker thread.</summary>
    private void Report(BuildOrderSearchProgress progress)
    {
        lock (_progressLock)
        {
            _history.Add(progress);
        }
    }

    /// <summary>Cancels a running search and waits for it before releasing resources.</summary>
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
