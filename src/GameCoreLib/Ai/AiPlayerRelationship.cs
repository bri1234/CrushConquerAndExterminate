/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Ai;

/// <summary>
/// Identifies how an entity owner or match participant relates to the observing AI player.
/// </summary>
public enum AiPlayerRelationship
{
    /// <summary>The owner is not a participating player.</summary>
    Neutral,

    /// <summary>The owner is the observing player.</summary>
    Own,

    /// <summary>The owner is a participating player on the same team.</summary>
    Allied,

    /// <summary>The owner is a participating player on another team.</summary>
    Enemy,
}
