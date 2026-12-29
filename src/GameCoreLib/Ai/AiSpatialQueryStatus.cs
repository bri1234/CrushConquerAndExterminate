/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Ai;

/// <summary>
/// Identifies the outcome of a bounded AI reachability query.
/// </summary>
public enum AiSpatialQueryStatus
{
    /// <summary>A route exists using legally known map information.</summary>
    Reachable,

    /// <summary>No route exists in the fully known searched area.</summary>
    Unreachable,

    /// <summary>Unexplored terrain prevents a definitive answer.</summary>
    Unknown,

    /// <summary>The caller-supplied search budget was exhausted.</summary>
    BudgetExceeded,
}

/// <summary>
/// Contains the outcome and optional movement cost of a bounded reachability query.
/// </summary>
/// <param name="Status">The query outcome.</param>
/// <param name="Cost">The route cost when the target is reachable.</param>
public readonly record struct AiPathQueryResult(AiSpatialQueryStatus Status, int? Cost);

/// <summary>
/// Identifies the outcome of a fog-of-war-safe building placement query.
/// </summary>
public enum AiBuildingPlacementStatus
{
    /// <summary>The building can currently be placed.</summary>
    CanPlace,

    /// <summary>The building cannot currently be placed.</summary>
    CannotPlace,

    /// <summary>Hidden map state could change the answer.</summary>
    Unknown,
}

/// <summary>
/// Identifies the outcome of a fog-of-war-safe aircraft landing query.
/// </summary>
public enum AiLandingSiteStatus
{
    /// <summary>The aircraft can currently touch down on the requested tile.</summary>
    CanLand,

    /// <summary>Terrain, a known structure, or a known ground unit forbids landing.</summary>
    CannotLand,

    /// <summary>Hidden map state could change the answer.</summary>
    Unknown,
}
