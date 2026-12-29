/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>Identifies the execution state of one placement-planner debug run.</summary>
internal enum PlacementPlannerPlaybackStatus
{
    /// <summary>No placement planner adapter is installed.</summary>
    Unavailable,

    /// <summary>The background planner is producing further steps.</summary>
    Running,

    /// <summary>The background planner returned normally.</summary>
    Completed,

    /// <summary>The user or screen lifetime cancelled the background planner.</summary>
    Cancelled,

    /// <summary>The planner produced no progress within the watchdog interval.</summary>
    Stalled,

    /// <summary>The background planner threw an unexpected exception.</summary>
    Failed,
}

/// <summary>Contains one immutable presentation snapshot of placement-planner playback.</summary>
internal sealed class PlacementPlannerPlayback
{
    /// <summary>Gets the one-based selected start-position number.</summary>
    internal int StartPositionNumber
    {
        get;
    }

    /// <summary>Gets the number of available start positions.</summary>
    internal int StartPositionCount
    {
        get;
    }

    /// <summary>Gets the selected start tile.</summary>
    internal Point StartTile
    {
        get;
    }

    /// <summary>Gets the received steps of the visible layers in trace order.</summary>
    internal IReadOnlyList<PlacementPlannerDebugStep> Steps
    {
        get;
    }

    /// <summary>Gets the background execution state.</summary>
    internal PlacementPlannerPlaybackStatus Status
    {
        get;
    }

    /// <summary>Gets an unavailable or failure explanation.</summary>
    internal string? Message
    {
        get;
    }

    /// <summary>Creates one immutable playback presentation snapshot.</summary>
    internal PlacementPlannerPlayback(
        int startPositionNumber,
        int startPositionCount,
        Point startTile,
        IEnumerable<PlacementPlannerDebugStep> steps,
        PlacementPlannerPlaybackStatus status,
        string? message)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(startPositionNumber);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(startPositionCount);
        ArgumentNullException.ThrowIfNull(steps);
        StartPositionNumber = startPositionNumber;
        StartPositionCount = startPositionCount;
        StartTile = startTile;
        Steps = Array.AsReadOnly(steps.ToArray());
        Status = status;
        Message = message;
    }
}
