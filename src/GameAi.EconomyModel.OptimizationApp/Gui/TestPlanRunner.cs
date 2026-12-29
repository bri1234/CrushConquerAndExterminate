using System.Globalization;
using System.Text.Json;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>
/// Runs the searches of a test plan one after another in a <see cref="SearchSession"/> and saves each result.
/// </summary>
/// <remarks>
/// The runner is driven from the UI thread: after every poll of the session, <see cref="Update"/> saves a
/// finished search and starts the next one. A test whose build order file already exists is skipped, so a plan
/// that was stopped or interrupted continues where it ended when it is started again.
/// </remarks>
internal sealed class TestPlanRunner
{
    private BuildOrderSearchSettings? _search;
    private string[] _states = [];
    private int _next;
    private int? _active;

    /// <summary>Gets the loaded plan, or null before loading.</summary>
    public TestPlan? Plan
    {
        get; private set;
    }
    /// <summary>Gets whether the plan is running, including the moments between two searches.</summary>
    public bool IsRunning
    {
        get; private set;
    }
    /// <summary>Gets the state of every test of the loaded plan, in plan order.</summary>
    public IReadOnlyList<string> States => _states;
    /// <summary>Gets the index of the test whose search is running, or null.</summary>
    public int? Active => _active;

    /// <summary>Loads a plan and resets the states of its tests; a failed load keeps the current plan.</summary>
    public void Load(string path)
    {
        if (IsRunning)
        {
            throw new InvalidOperationException("A test plan is running.");
        }

        TestPlan plan = TestPlanFormat.Read(path);
        Plan = plan;
        _states = plan.Tests.Select(_ => "pending").ToArray();
        _active = null;
    }

    /// <summary>Starts the loaded plan from its first test with a snapshot of the search settings.</summary>
    public void Start(SearchSession session, BuildOrderSearchSettings search)
    {
        if (Plan is null)
        {
            throw new InvalidOperationException("Load a test plan first.");
        }

        if (IsRunning || session.IsBusy)
        {
            throw new InvalidOperationException("A search is already running.");
        }

        _search = search;
        _states = Plan.Tests.Select(_ => "pending").ToArray();
        _next = 0;
        _active = null;
        IsRunning = true;
        StartNext(session);
    }

    /// <summary>Stops the plan; the caller stops the running search, whose result is not saved.</summary>
    public void Stop()
    {
        if (!IsRunning)
        {
            return;
        }

        IsRunning = false;
        if (_active is int index)
        {
            _states[index] = "stopped";
        }

        _active = null;
    }

    /// <summary>Saves the result of a finished search and starts the next test.</summary>
    public void Update(SearchSession session)
    {
        if (!IsRunning || session.IsBusy)
        {
            return;
        }

        if (_active is int index)
        {
            _states[index] = Finish(session, Plan!.Tests[index]);
            _active = null;
        }
        StartNext(session);
    }

    /// <summary>Writes the build order and the optional report of a completed search and describes the outcome.</summary>
    private static string Finish(SearchSession session, TestPlanTest test)
    {
        if (session.Outcome is not { IsPartial: false } outcome)
        {
            return $"failed: {session.Error ?? session.Status}";
        }

        try
        {
            Write(test.BuildOrderFile, outcome.StrategyJson);
            if (test.ReportFile is { } report)
            {
                Write(report, JsonSerializer.Serialize(outcome.CreateReport(), EconomyConfigurationFormat.JsonOptions));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"failed: {exception.Message}";
        }
        var score = outcome.Result.Score;
        return string.Format(CultureInfo.InvariantCulture, "saved: fulfillment {0:0.###}, value {1:#,0.##}, {2:hh\\:mm\\:ss}",
            score.Fulfillment, score.Value, session.Elapsed);
    }

    /// <summary>Starts the next test that has no build order file yet, or ends the plan.</summary>
    private void StartNext(SearchSession session)
    {
        for (; _next < Plan!.Tests.Count; _next++)
        {
            var test = Plan.Tests[_next];
            if (File.Exists(test.BuildOrderFile))
            {
                _states[_next] = "skipped: build order exists";
                continue;
            }
            try
            {
                var objective = EconomyConfigurationFormat.ReadObjective(File.ReadAllText(test.ObjectiveFile));
                session.Start(new()
                {
                    Scenarios = [],
                    Objective = objective,
                    Search = _search
                }, test.Faction, test.ScenarioFiles, []);
            }
            catch (Exception exception)
            {
                _states[_next] = $"failed: {exception.Message}";
                continue;
            }
            _states[_next] = "running";
            _active = _next++;
            return;
        }
        IsRunning = false;
    }

    /// <summary>Writes a result file and creates its directory when needed.</summary>
    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
