using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using GameRecordingLib;

namespace GameAi.EconomyModel.TrainingApp.FullGame;

/// <summary>Collects preparation and steady-state costs independently of deterministic game decisions.</summary>
internal sealed class ReleaseObserver : IMatchObserver, IAiDiagnosticsSink, IDisposable
{
    private readonly MatchRecorder? _recorder;
    private readonly List<AiThinkRecord> _calls = [];
    private readonly Dictionary<string, int> _candidates = [];
    private HeadlessMatch? _match;

    /// <summary>Retains the recording needed to diagnose a failed matrix case.</summary>
    internal ReleaseObserver(string? directory) => _recorder = directory is null ? null : new(new MatchRecorderOptions
    { OutputDirectory = directory, SampleIntervalTicks = 200, Revision = RecordingRevision.TryDetect() });

    /// <inheritdoc/>
    public ISimulationEventSink? SimulationEvents => ((IMatchObserver?)_recorder)?.SimulationEvents;
    /// <inheritdoc/>
    public IAiDiagnosticsSink AiDiagnostics => this;
    /// <inheritdoc/>
    public void OnStarted(HeadlessMatch match) { _match = match; _recorder?.OnStarted(match); }
    /// <inheritdoc/>
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands) => _recorder?.OnTickApplied(match, commands);

    /// <summary>Retains bounded candidate counts from the actor's own diagnostic records.</summary>
    public void OnDecision(AiDecisionRecord record)
    {
        ((IMatchObserver?)_recorder)?.AiDiagnostics?.OnDecision(record);
        if (record.PlayerId != 1) return;
        foreach (var pair in record.Values)
        {
            int? count = pair.Key == "candidates" && pair.Value is int number ? number :
                pair.Key is "alternatives" or "choices" or "scores" && pair.Value is System.Collections.ICollection collection
                    ? collection.Count : null;
            string policy = record.Source == "StrategyManager" && record.Decision == "Composition" ? "CompositionController" : record.Source;
            if (count is { } value) _candidates[policy] = Math.Max(_candidates.GetValueOrDefault(policy), value);
        }
    }

    /// <summary>Measures Neon only; opponent work has a separate recording.</summary>
    public void OnThink(AiThinkRecord record)
    {
        ((IMatchObserver?)_recorder)?.AiDiagnostics?.OnThink(record);
        if (record.PlayerId == 1) _calls.Add(record);
    }

    /// <summary>Finalizes the ordinary recording after the simulation stops.</summary>
    internal void Complete() => _recorder?.Complete(_match!);

    /// <summary>Enforces the registered tail latency and command budget independently of game outcomes.</summary>
    internal bool WithinLimits
    {
        get
        {
            var calls = _calls.Where(call => call.Phase == AiThinkPhase.Think).ToArray();
            var times = calls.Select(call => call.ElapsedMicroseconds / 1000d).Order().ToArray();
            return times.Length > 0 && Quantile(times, .99) <= 20 && times[^1] <= 100 &&
                calls.All(call => !call.Failed && call.RemainingBudget >= 0 && call.BudgetExhaustedCommands == 0);
        }
    }

    /// <summary>Reports all calls, including initial JIT costs, without changing any deadline at runtime.</summary>
    internal object Summary() => new
    {
        Preparation = Measure(_calls.Where(call => call.Phase == AiThinkPhase.Prepare).ToArray()),
        Steady = Measure(_calls.Where(call => call.Phase == AiThinkPhase.Think).ToArray()),
        MaximumCandidates = _candidates,
        SlowestCalls = _calls.Where(call => call.Phase == AiThinkPhase.Think).OrderByDescending(call => call.ElapsedMicroseconds).Take(5).ToArray(),
    };

    /// <summary>Computes nearest-rank percentiles and deterministic command use.</summary>
    private static object Measure(AiThinkRecord[] calls)
    {
        var times = calls.Select(call => call.ElapsedMicroseconds / 1000d).Order().ToArray();
        var allocations = calls.Select(call => (double)call.AllocatedBytes).Order().ToArray();
        return new { Count = calls.Length, Milliseconds = Percentiles(times), AllocatedBytes = Percentiles(allocations),
            MaximumCommands = calls.Max(call => call.AcceptedCommands),
            MaximumBudgetUnits = calls[0].Phase == AiThinkPhase.Prepare ? 0 : calls.Max(call => 8 - call.RemainingBudget), Rejected = calls.Sum(call => call.RejectedCommands),
            BudgetExhausted = calls.Sum(call => call.BudgetExhaustedCommands), Failed = calls.Count(call => call.Failed),
            WithinTimeLimits = calls[0].Phase == AiThinkPhase.Prepare || Quantile(times, .99) <= 20 && times[^1] <= 100 };
    }

    /// <summary>Reports latency and allocation tails using the same definition.</summary>
    private static object Percentiles(double[] values) => new { P50 = Quantile(values, .5), P95 = Quantile(values, .95), P99 = Quantile(values, .99), Maximum = values[^1] };

    /// <summary>Returns a nearest-rank percentile of a nonempty sorted measurement sequence.</summary>
    private static double Quantile(double[] values, double percentile) => values[Math.Max(0, (int)Math.Ceiling(values.Length * percentile) - 1)];

    /// <inheritdoc/>
    public void Dispose() => _recorder?.Dispose();
}
