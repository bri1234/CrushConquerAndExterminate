/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Identifies how much one player currently knows about a map tile.
/// </summary>
public enum FogOfWarTileState
{
    /// <summary>The tile has never been inside the player's sight range.</summary>
    Unexplored,

    /// <summary>The tile was seen before but is outside the current sight range.</summary>
    Explored,

    /// <summary>The tile is inside the current sight range.</summary>
    Visible,
}
