/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameApp.GameScreen;

/// <summary>Identifies an independently visible group of placement-planner diagnostics.</summary>
internal enum PlacementPlannerDebugLayer
{
    /// <summary>The terrain regions, chokepoints, and region ratings.</summary>
    Regions,

    /// <summary>The rated and rejected camp sites.</summary>
    CampSites,

    /// <summary>The selected camp with its buildings.</summary>
    Camp,

    /// <summary>The scored and selected tower sites around the camp.</summary>
    Towers,
}
