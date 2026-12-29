/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer;
using GameRecordingLib.Records;
using Microsoft.Xna.Framework;

namespace GameRecordingLib;

/// <summary>
/// Records a headless match into a directory of JSON files for later analysis.
/// </summary>
/// <remarks>
/// <para>
/// Pass the recorder to <see cref="HeadlessMatch.Create"/>. It writes these files:
/// <c>setup.json</c> (reproduction data), <c>terrain.json</c> (static map with regions,
/// chokepoints, oil sources, and starts), <c>timeseries.jsonl</c> (one sample per interval),
/// <c>events.jsonl</c> (changes, commands, damage, deaths), <c>ai.jsonl</c> (decisions and
/// per-call measurements of the computer players), <c>snapshots/tick-N.json</c> (every entity),
/// and, after <see cref="Complete"/>, <c>result.json</c>.
/// </para>
/// <para>
/// The recorder only reads. A recorded match reaches the same state hash as an unrecorded one.
/// One instance records one match and is not thread-safe.
/// </para>
/// </remarks>
public sealed class MatchRecorder : IMatchObserver, ISimulationEventSink, IAiDiagnosticsSink, IDisposable
{
    /// <summary>The version of the file layout and field names.</summary>
    public const int FormatVersion = 4;

    private readonly MatchRecorderOptions _options;
    private readonly HashSet<int> _snapshotTicks;
    private readonly JsonLinesWriter _timeSeries;
    private readonly JsonLinesWriter _events;
    private readonly JsonLinesWriter _ai;
    private readonly EntityChangeTracker _entities = new();
    private readonly ProductionOrderTracker _orders = new();
    private readonly DamageAccumulator _damage = new();
    private readonly List<(int Tick, ulong Hash)> _stateHashes = [];
    private readonly List<(int Owner, string Reason, Guid? ExtractorId)> _routeMeasurements = [];
    private int _lastSampleTick = -1;
    private int _lastSnapshotTick = -1;
    private bool _isDisposed;

    /// <summary>
    /// Creates the output directory and opens the recording files.
    /// </summary>
    /// <param name="options">Where and how often to record.</param>
    public MatchRecorder(MatchRecorderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.OutputDirectory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.SampleIntervalTicks);
        _options = options;
        _snapshotTicks = options.SnapshotTicks.ToHashSet();
        Directory.CreateDirectory(Path.Combine(options.OutputDirectory, "snapshots"));
        _timeSeries = new JsonLinesWriter(Path.Combine(options.OutputDirectory, "timeseries.jsonl"));
        _events = new JsonLinesWriter(Path.Combine(options.OutputDirectory, "events.jsonl"));
        _ai = new JsonLinesWriter(Path.Combine(options.OutputDirectory, "ai.jsonl"));
    }

    /// <summary>Gets the directory that receives the recording.</summary>
    public string OutputDirectory => _options.OutputDirectory;

    /// <summary>Gets the state hash of every written sample, for comparisons with another run.</summary>
    public IReadOnlyList<(int Tick, ulong Hash)> StateHashes => _stateHashes;

    /// <inheritdoc />
    ISimulationEventSink? IMatchObserver.SimulationEvents => this;

    /// <inheritdoc />
    IAiDiagnosticsSink? IMatchObserver.AiDiagnostics => this;

    /// <inheritdoc />
    public void OnStarted(HeadlessMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        RecordingJson.WriteFile(Path.Combine(OutputDirectory, "setup.json"), new SetupRecord(FormatVersion,
            _options.Revision, DateTime.UtcNow, _options.SampleIntervalTicks, match.Metadata,
            TerrainExporter.StartPositions(match)));
        RecordingJson.WriteFile(Path.Combine(OutputDirectory, "terrain.json"), TerrainExporter.Create(match));
        _entities.Initialize(match.State.Map, match.CurrentTick);
        _orders.Initialize(match.State.Production);
        WriteSample(match);
        WriteSnapshot(match);
    }

    /// <inheritdoc />
    public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(match);
        int tick = match.CurrentTick;
        _entities.Update(match.State.Map, tick, WriteEntityEvent);
        _orders.Update(match.State.Production, tick, _events.Write);
        WriteRouteMeasurements(match);
        if (tick % _options.SampleIntervalTicks == 0)
        {
            WriteSample(match);
        }

        if (_snapshotTicks.Contains(tick))
        {
            WriteSnapshot(match);
        }
    }

    /// <inheritdoc />
    public void OnCommandApplied(int tick, GameCommand command, bool accepted)
    {
        int? definitionId = command.DefinitionId == 0 ? null : command.DefinitionId;
        int? quantity = command.Quantity == 0 ? null : command.Quantity;
        Point? destination = command.Destination == default
            ? null
            : GameCoreLib.Ai.Support.AiGeometry.GetTile(command.Destination);
        _events.Write<RecordedEvent>(new CommandEvent(tick, command.PlayerId, command.Sequence, command.Kind,
            accepted, command.UnitId == Guid.Empty ? null : command.UnitId, command.TargetEntityId, definitionId,
            quantity, destination));
    }

    /// <inheritdoc />
    public void OnDamage(int tick, DamageableEntity target, int amount, int? attackerOwnerId,
        DamageableEntity? attacker) =>
        _damage.Add(tick, target, amount, attackerOwnerId, attacker);

    /// <inheritdoc />
    public void OnDestroyed(int tick, DamageableEntity victim, EntityDeathCause cause, int? killerOwnerId,
        DamageableEntity? killer)
    {
        int definitionId = EntityFacts.DefinitionId(victim);
        _events.Write<RecordedEvent>(new DestroyedEvent(tick, victim.Id, EntityFacts.Kind(victim), victim.OwnerId,
            definitionId, EntityFacts.Name(definitionId), EntityFacts.Tile(victim), cause, killer?.Id, killerOwnerId,
            killer is null ? null : EntityFacts.DefinitionId(killer)));
    }

    /// <inheritdoc />
    public void OnDecision(AiDecisionRecord record) => _ai.Write<AiLine>(AiDecisionLine.From(record));

    /// <inheritdoc />
    public void OnThink(AiThinkRecord record) => _ai.Write<AiLine>(AiThinkLine.From(record));

    /// <summary>Writes a full snapshot of the current tick, for example when a viewer asks for one.</summary>
    /// <param name="match">The recorded match between two ticks.</param>
    /// <returns>The path of the written snapshot file.</returns>
    public string WriteSnapshot(HeadlessMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        string path = Path.Combine(OutputDirectory, "snapshots", MatchRecording.SnapshotFileName(match.CurrentTick));
        RecordingJson.WriteFile(path, SnapshotBuilder.Create(match.State));
        _lastSnapshotTick = match.CurrentTick;
        return path;
    }

    /// <summary>
    /// Writes the last sample, a final snapshot, and the result, then closes the files.
    /// </summary>
    /// <param name="match">The recorded match after its last tick.</param>
    public void Complete(HeadlessMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        if (_lastSampleTick != match.CurrentTick)
        {
            WriteSample(match);
        }

        _damage.Flush(_events.Write);
        if (_lastSnapshotTick != match.CurrentTick)
        {
            WriteSnapshot(match);
        }

        RecordingJson.WriteFile(Path.Combine(OutputDirectory, "result.json"), match.CreateResult());
        Dispose();
    }

    /// <summary>Flushes and closes the recording files.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _timeSeries.Dispose();
        _events.Dispose();
        _ai.Dispose();
    }

    /// <summary>
    /// Writes an entity event and remembers a route measurement when an extractor appeared or a power
    /// station became operational.
    /// </summary>
    /// <param name="change">The entity event.</param>
    private void WriteEntityEvent(RecordedEvent change)
    {
        _events.Write(change);
        switch (change)
        {
            case EntityTransformedEvent transform when EntityFacts.IsExtractor(transform.Kind, transform.DefinitionId):
                _routeMeasurements.Add((transform.Owner, "extractorPlaced", transform.Id));
                break;
            case EntityCreatedEvent created when EntityFacts.IsExtractor(created.Kind, created.DefinitionId):
                _routeMeasurements.Add((created.Owner, "extractorPlaced", created.Id));
                break;
            case StructureStateChangedEvent state when state.To == GameCoreLib.Enums.StructureState.Operational &&
                EntityFacts.IsPowerStation(state.DefinitionId):
                _routeMeasurements.Add((state.Owner, "powerStationOperational", null));
                break;
        }
    }

    /// <summary>Measures the remembered tanker route costs once the tick is complete.</summary>
    /// <param name="match">The match after the applied tick.</param>
    private void WriteRouteMeasurements(HeadlessMatch match)
    {
        foreach ((int owner, string reason, Guid? extractorId) in _routeMeasurements)
        {
            if (OilRouteCostMeter.Measure(match.State, owner, reason, extractorId) is { } costs)
            {
                _events.Write<RecordedEvent>(costs);
            }
        }

        _routeMeasurements.Clear();
    }

    /// <summary>Writes the damage of the ended interval and one time-series sample.</summary>
    /// <param name="match">The recorded match between two ticks.</param>
    private void WriteSample(HeadlessMatch match)
    {
        _damage.Flush(_events.Write);
        TimeSeriesSample sample = TimeSeriesSampler.Create(match);
        _timeSeries.Write(sample);
        _stateHashes.Add((sample.Tick, sample.StateHash));
        _lastSampleTick = match.CurrentTick;
        _timeSeries.Flush();
        _events.Flush();
        _ai.Flush();
    }
}
