/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameApp.GameScreen;

/// <summary>Contains one immutable, presentation-ready placement-planner trace step.</summary>
internal sealed class PlacementPlannerDebugStep
{
    /// <summary>Gets the overlay layer that shows or hides this step.</summary>
    internal PlacementPlannerDebugLayer Layer
    {
        get;
    }

    /// <summary>Gets the short step name.</summary>
    internal string Title
    {
        get;
    }

    /// <summary>Gets the human-readable step detail.</summary>
    internal string Message
    {
        get;
    }

    /// <summary>Gets the rectangles visible at this step.</summary>
    internal IReadOnlyList<PlacementPlannerDebugRectangle> Rectangles
    {
        get;
    }

    /// <summary>Gets the paths visible at this step.</summary>
    internal IReadOnlyList<PlacementPlannerDebugPath> Paths
    {
        get;
    }

    /// <summary>Gets the markers visible at this step.</summary>
    internal IReadOnlyList<PlacementPlannerDebugMarker> Markers
    {
        get;
    }

    /// <summary>Gets the tile-anchored texts visible at this step.</summary>
    internal IReadOnlyList<PlacementPlannerDebugLabel> Labels
    {
        get;
    }

    /// <summary>Gets the buildings drawn as translucent sprites at this step.</summary>
    internal IReadOnlyList<PlacementPlannerDebugBuilding> Buildings
    {
        get;
    }

    /// <summary>Creates a step by copying all supplied presentation data.</summary>
    /// <param name="layer">The overlay layer that shows or hides the step.</param>
    /// <param name="title">The short step name.</param>
    /// <param name="message">The human-readable detail.</param>
    /// <param name="rectangles">The optional tile rectangles.</param>
    /// <param name="paths">The optional tile paths.</param>
    /// <param name="markers">The optional tile markers.</param>
    /// <param name="labels">The optional tile-anchored texts.</param>
    /// <param name="buildings">The optional buildings drawn as sprites.</param>
    internal PlacementPlannerDebugStep(
        PlacementPlannerDebugLayer layer,
        string title,
        string message,
        IEnumerable<PlacementPlannerDebugRectangle>? rectangles = null,
        IEnumerable<PlacementPlannerDebugPath>? paths = null,
        IEnumerable<PlacementPlannerDebugMarker>? markers = null,
        IEnumerable<PlacementPlannerDebugLabel>? labels = null,
        IEnumerable<PlacementPlannerDebugBuilding>? buildings = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(message);
        Layer = layer;
        Title = title;
        Message = message;
        Rectangles = Array.AsReadOnly(rectangles?.ToArray() ?? []);
        Paths = Array.AsReadOnly(paths?.ToArray() ?? []);
        Markers = Array.AsReadOnly(markers?.ToArray() ?? []);
        Labels = Array.AsReadOnly(labels?.ToArray() ?? []);
        Buildings = Array.AsReadOnly(buildings?.ToArray() ?? []);
    }
}
