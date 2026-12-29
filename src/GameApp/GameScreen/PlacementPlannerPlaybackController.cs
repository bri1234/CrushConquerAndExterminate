/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Collections.Concurrent;
using GameCoreLib;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>Owns layer visibility, start and faction selection, and worker state for placement-planner diagnostics.</summary>
/// <remarks>
/// The screens map their own hotkeys to these operations, so every screen describes exactly the
/// keys it handles.
/// </remarks>
internal sealed class PlacementPlannerPlaybackController
{
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(10);
    private static readonly PlacementPlannerDebugLayer[] AllLayers =
        Enum.GetValues<PlacementPlannerDebugLayer>();
    private readonly PlacementPlannerDebugRunner? _run;
    private readonly ConcurrentQueue<WorkerUpdate> _pendingUpdates = new();
    private readonly List<PlacementPlannerDebugStep> _steps = [];
    private readonly HashSet<PlacementPlannerDebugLayer> _visibleLayers = [];
    private GameLevel? _level;
    private IReadOnlyList<StartPosition> _starts = [];
    private CancellationTokenSource? _cancellation;
    private GameSpriteFaction _faction = GameSpriteFaction.Remnants;
    private int _selectedStartIndex;
    private int _generation;
    private TimeSpan _timeWithoutProgress;
    private PlacementPlannerPlaybackStatus _status = PlacementPlannerPlaybackStatus.Cancelled;
    private string? _message;

    /// <summary>Gets the current overlay, or null while every layer is hidden.</summary>
    internal PlacementPlannerDebugOverlay? Overlay =>
        _visibleLayers.Count > 0 && _starts.Count > 0 ? CreateOverlay() : null;

    /// <summary>Gets the currently selected zero-based start index.</summary>
    internal int SelectedStartIndex => _selectedStartIndex;

    /// <summary>Gets the layers whose steps are currently shown.</summary>
    internal IReadOnlySet<PlacementPlannerDebugLayer> VisibleLayers => _visibleLayers;

    /// <summary>Creates an unavailable framework awaiting a planner adapter.</summary>
    internal PlacementPlannerPlaybackController()
    {
    }

    /// <summary>Creates a framework backed by an injectable planner adapter.</summary>
    /// <param name="run">The adapter executed on a worker thread.</param>
    internal PlacementPlannerPlaybackController(PlacementPlannerDebugRunner run)
    {
        ArgumentNullException.ThrowIfNull(run);
        _run = run;
    }

    /// <summary>Attaches a level, selects its first start, and starts planning it.</summary>
    /// <param name="level">The displayed level.</param>
    /// <param name="visibleLayers">The layers shown initially.</param>
    /// <param name="faction">The faction to plan for, or null to keep the current selection.</param>
    /// <remarks>Without an explicit faction, switching the map keeps the current selection.</remarks>
    internal void Attach(GameLevel level, IEnumerable<PlacementPlannerDebugLayer> visibleLayers,
        GameSpriteFaction? faction = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(visibleLayers);
        // Copies first, because callers may pass the current visible layers back in.
        PlacementPlannerDebugLayer[] layers = visibleLayers.ToArray();
        _visibleLayers.Clear();
        _visibleLayers.UnionWith(layers);
        if (faction is GameSpriteFaction selectedFaction)
        {
            _faction = selectedFaction;
        }

        _level = level;
        _starts = level.StartPositions.Take(GameRules.MaximumPlayerCount).ToArray();
        _selectedStartIndex = 0;
        StartRun();
    }

    /// <summary>Consumes worker progress and marks a planner without progress as stalled.</summary>
    /// <param name="elapsed">Elapsed presentation time used by the watchdog.</param>
    internal void Update(TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        bool receivedProgress = DrainUpdates();
        if (_status != PlacementPlannerPlaybackStatus.Running)
        {
            return;
        }

        _timeWithoutProgress = receivedProgress
            ? TimeSpan.Zero
            : _timeWithoutProgress + elapsed;
        if (_timeWithoutProgress >= StallTimeout)
        {
            _status = PlacementPlannerPlaybackStatus.Stalled;
            _message = "No trace progress for 10 seconds; cancellation requested.";
            _cancellation?.Cancel();
        }
    }

    /// <summary>Shows or hides the steps of one layer.</summary>
    /// <param name="layer">The layer to toggle.</param>
    internal void ToggleLayer(PlacementPlannerDebugLayer layer)
    {
        if (!_visibleLayers.Remove(layer))
        {
            _visibleLayers.Add(layer);
        }
    }

    /// <summary>Hides every layer when any is visible, and otherwise shows all layers.</summary>
    internal void ToggleAllLayers()
    {
        if (_visibleLayers.Count > 0)
        {
            _visibleLayers.Clear();
        }
        else
        {
            _visibleLayers.UnionWith(AllLayers);
        }
    }

    /// <summary>Selects the next playable faction and plans the selected start again.</summary>
    internal void CycleFaction()
    {
        _faction = GetNextFaction(_faction);
        StartRun();
    }

    /// <summary>Selects another start with wraparound and plans it.</summary>
    /// <param name="offset">The number of starts to move; negative values move backward.</param>
    internal void SelectStart(int offset)
    {
        if (_starts.Count == 0)
        {
            return;
        }

        _selectedStartIndex = (_selectedStartIndex + offset + _starts.Count) % _starts.Count;
        StartRun();
    }

    /// <summary>Cancels the worker and clears all attached-level state.</summary>
    internal void Reset()
    {
        _cancellation?.Cancel();
        _cancellation = null;
        _generation++;
        _level = null;
        _starts = [];
        _steps.Clear();
        while (_pendingUpdates.TryDequeue(out _))
        {
        }

        _visibleLayers.Clear();
        _selectedStartIndex = 0;
        _timeWithoutProgress = TimeSpan.Zero;
        _status = PlacementPlannerPlaybackStatus.Cancelled;
        _message = null;
        _faction = GameSpriteFaction.Remnants;
    }

    /// <summary>Starts one isolated diagnostic generation or reports a missing adapter.</summary>
    private void StartRun()
    {
        _cancellation?.Cancel();
        _cancellation = null;
        _generation++;
        int generation = _generation;
        while (_pendingUpdates.TryDequeue(out _))
        {
        }

        _steps.Clear();
        _timeWithoutProgress = TimeSpan.Zero;
        _message = null;
        if (_level is null || _starts.Count == 0)
        {
            _status = PlacementPlannerPlaybackStatus.Failed;
            _message = "The level has no start positions.";
            return;
        }

        if (_run is null)
        {
            _status = PlacementPlannerPlaybackStatus.Unavailable;
            _message = "Placement planner unavailable.";
            return;
        }

        _status = PlacementPlannerPlaybackStatus.Running;
        _cancellation = new CancellationTokenSource();
        CancellationToken token = _cancellation.Token;
        GameLevel level = _level;
        StartPosition start = _starts[_selectedStartIndex];
        GameSpriteFaction faction = _faction;
        _ = Task.Run(
            () => RunWorker(level, start, faction, generation, token),
            CancellationToken.None);
    }

    /// <summary>Runs one adapter generation and converts termination into worker updates.</summary>
    private void RunWorker(
        GameLevel level,
        StartPosition start,
        GameSpriteFaction faction,
        int generation,
        CancellationToken token)
    {
        try
        {
            _run!(
                level,
                start,
                faction,
                step => _pendingUpdates.Enqueue(WorkerUpdate.Trace(generation, step)),
                token);
            _pendingUpdates.Enqueue(WorkerUpdate.Completed(generation));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            _pendingUpdates.Enqueue(WorkerUpdate.Cancelled(generation));
        }
        catch (Exception exception)
        {
            _pendingUpdates.Enqueue(WorkerUpdate.Failed(generation, exception.Message));
        }
    }

    /// <summary>Applies queued worker events on the GameApp thread.</summary>
    /// <returns>Whether current-generation progress arrived.</returns>
    private bool DrainUpdates()
    {
        bool receivedProgress = false;
        while (_pendingUpdates.TryDequeue(out WorkerUpdate update))
        {
            if (update.Generation != _generation)
            {
                continue;
            }

            if (update.Step is PlacementPlannerDebugStep step)
            {
                _steps.Add(step);
                receivedProgress = true;
            }

            if (update.Status is PlacementPlannerPlaybackStatus status &&
                _status != PlacementPlannerPlaybackStatus.Stalled)
            {
                _status = status;
                _message = update.Message;
            }
        }

        return receivedProgress;
    }

    /// <summary>Creates the immutable overlay consumed by the renderer this frame.</summary>
    private PlacementPlannerDebugOverlay CreateOverlay()
    {
        StartPosition start = _starts[_selectedStartIndex];
        var startTile = new Point(
            start.PosX / MapTile.WidthInPixels,
            start.PosY / MapTile.HeightInPixels);
        var playback = new PlacementPlannerPlayback(
            _selectedStartIndex + 1,
            _starts.Count,
            startTile,
            _steps.Where(step => _visibleLayers.Contains(step.Layer)),
            _status,
            _message);
        return new PlacementPlannerDebugOverlay(_faction, playback);
    }

    /// <summary>Cycles through the playable factions in stable order.</summary>
    private static GameSpriteFaction GetNextFaction(GameSpriteFaction faction) => faction switch
    {
        GameSpriteFaction.Remnants => GameSpriteFaction.Ashborn,
        GameSpriteFaction.Ashborn => GameSpriteFaction.Mechanoids,
        GameSpriteFaction.Mechanoids => GameSpriteFaction.Remnants,
        _ => throw new ArgumentOutOfRangeException(nameof(faction)),
    };

    /// <summary>Transfers one trace or terminal worker event to the GameApp thread.</summary>
    private readonly record struct WorkerUpdate(
        int Generation,
        PlacementPlannerDebugStep? Step,
        PlacementPlannerPlaybackStatus? Status,
        string? Message)
    {
        /// <summary>Creates one trace update.</summary>
        internal static WorkerUpdate Trace(int generation, PlacementPlannerDebugStep step) =>
            new(generation, step, null, null);

        /// <summary>Creates one successful terminal update.</summary>
        internal static WorkerUpdate Completed(int generation) =>
            new(generation, null, PlacementPlannerPlaybackStatus.Completed, null);

        /// <summary>Creates one cooperative-cancellation update.</summary>
        internal static WorkerUpdate Cancelled(int generation) =>
            new(generation, null, PlacementPlannerPlaybackStatus.Cancelled, null);

        /// <summary>Creates one unexpected-failure update.</summary>
        internal static WorkerUpdate Failed(int generation, string message) =>
            new(generation, null, PlacementPlannerPlaybackStatus.Failed, message);
    }
}
