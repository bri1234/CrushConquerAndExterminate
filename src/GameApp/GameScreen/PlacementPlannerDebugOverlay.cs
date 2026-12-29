/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.SpriteFiles;

namespace GameApp.GameScreen;

/// <summary>Contains the immutable placement-planner diagnostics rendered in one frame.</summary>
internal sealed class PlacementPlannerDebugOverlay
{
    /// <summary>Gets the faction selected for the planning run.</summary>
    internal GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the current immutable playback state.</summary>
    internal PlacementPlannerPlayback Playback
    {
        get;
    }

    /// <summary>Creates one overlay presentation snapshot.</summary>
    /// <param name="faction">The faction selected for planning.</param>
    /// <param name="playback">The current playback state.</param>
    internal PlacementPlannerDebugOverlay(
        GameSpriteFaction faction,
        PlacementPlannerPlayback playback)
    {
        ArgumentNullException.ThrowIfNull(playback);
        Faction = faction;
        Playback = playback;
    }
}
