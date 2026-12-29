/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameApp.GameScreen;

/// <summary>Identifies a presentation color without exposing planner-specific semantics.</summary>
internal enum PlacementPlannerDebugStyle
{
    /// <summary>The primary location or structure.</summary>
    Primary,

    /// <summary>A secondary structure or area.</summary>
    Secondary,

    /// <summary>A resource-related location.</summary>
    Resource,

    /// <summary>An energy-related location.</summary>
    Energy,

    /// <summary>A shared movement area.</summary>
    Traffic,

    /// <summary>An exit or access area.</summary>
    Exit,

    /// <summary>A defensive location.</summary>
    Defense,

    /// <summary>A terrain region colored by its rectangle palette index.</summary>
    Region,

    /// <summary>An approach path.</summary>
    Approach,

    /// <summary>A regular route.</summary>
    Route,

    /// <summary>A candidate location.</summary>
    Candidate,

    /// <summary>The currently inspected location.</summary>
    Focus,

    /// <summary>An invalid or rejected location.</summary>
    Error,
}
