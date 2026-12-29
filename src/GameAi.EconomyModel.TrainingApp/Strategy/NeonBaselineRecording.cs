/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using GameRecordingLib;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Records an economic evaluator's match without changing its commands or intervention schedule.</summary>
internal sealed class NeonBaselineRecording : IMatchObserver, IDisposable
{
    /// <summary>The existing recorder receiving diagnostics, transient events and snapshots.</summary>
    private readonly MatchRecorder _recorder;

    /// <summary>The match retained solely to finalize its recording after evaluation.</summary>
    private HeadlessMatch? _match;

    /// <summary>Creates one recording with samples around the curriculum's midpoint interventions.</summary>
    internal NeonBaselineRecording(string directory)
    {
        _recorder = new(new MatchRecorderOptions
        {
            OutputDirectory = directory,
            SampleIntervalTicks = 200,
            SnapshotTicks = [11960, 12000, 12040, 14400, 16000],
            Revision = RecordingRevision.TryDetect(),
        });
    }

    /// <inheritdoc/>
    public ISimulationEventSink? SimulationEvents => _recorder;

    /// <inheritdoc/>
    public IAiDiagnosticsSink? AiDiagnostics => _recorder;

    /// <inheritdoc/>
    public void OnStarted(HeadlessMatch match)
    {
        _match = match;
        _recorder.OnStarted(match);
    }

    /// <inheritdoc/>
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands) =>
        _recorder.OnTickApplied(match, commands);

    /// <summary>Flushes the final state while the evaluator's authoritative match is still available.</summary>
    internal void Complete() => _recorder.Complete(_match ?? throw new InvalidOperationException("No baseline match was started."));

    /// <inheritdoc/>
    public void Dispose() => _recorder.Dispose();
}
