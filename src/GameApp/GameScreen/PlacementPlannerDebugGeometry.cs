/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Map;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>Describes one tile-space rectangle supplied by a placement planner adapter.</summary>
/// <param name="Style">The presentation style.</param>
/// <param name="Bounds">The complete tile-space bounds.</param>
/// <param name="Layer">The drawing layer; lower values are drawn first.</param>
/// <param name="Strength">The normalized color strength.</param>
/// <param name="DrawBorder">Whether a border is drawn around the rectangle.</param>
/// <param name="PaletteIndex">The region palette entry used by region rectangles.</param>
internal readonly record struct PlacementPlannerDebugRectangle(
    PlacementPlannerDebugStyle Style,
    Rectangle Bounds,
    int Layer = 1,
    float Strength = 1f,
    bool DrawBorder = true,
    int PaletteIndex = 0);

/// <summary>Describes one tile-space marker supplied by a placement planner adapter.</summary>
/// <param name="Style">The presentation style.</param>
/// <param name="Tile">The marked tile.</param>
/// <param name="Radius">The marker radius in world pixels.</param>
internal readonly record struct PlacementPlannerDebugMarker(
    PlacementPlannerDebugStyle Style,
    Point Tile,
    int Radius = 2);

/// <summary>Describes one text centered on a tile by a placement planner adapter.</summary>
/// <param name="Tile">The tile the text is centered on.</param>
/// <param name="Text">The text, which may span several lines.</param>
internal readonly record struct PlacementPlannerDebugLabel(
    Point Tile,
    string Text);

/// <summary>Describes one building drawn as a translucent sprite by a placement planner adapter.</summary>
/// <param name="DefinitionId">The building definition identifier.</param>
/// <param name="AnchorTile">The anchor tile of the building.</param>
internal readonly record struct PlacementPlannerDebugBuilding(
    int DefinitionId,
    Point AnchorTile);

/// <summary>Owns one immutable tile route supplied by a placement planner adapter.</summary>
internal sealed class PlacementPlannerDebugPath
{
    /// <summary>Gets the presentation style.</summary>
    internal PlacementPlannerDebugStyle Style
    {
        get;
    }

    /// <summary>Gets the route tiles in traversal order.</summary>
    internal IReadOnlyList<Point> Tiles
    {
        get;
    }

    /// <summary>Creates a route by copying its tiles.</summary>
    /// <param name="style">The presentation style.</param>
    /// <param name="tiles">The ordered route tiles.</param>
    internal PlacementPlannerDebugPath(
        PlacementPlannerDebugStyle style,
        IEnumerable<Point> tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        Style = style;
        Tiles = Array.AsReadOnly(tiles.ToArray());
    }
}

/// <summary>Converts neutral tile-space diagnostics into renderer coordinates.</summary>
internal static class PlacementPlannerDebugGeometry
{
    /// <summary>Converts tile bounds into camera-relative world-pixel bounds.</summary>
    /// <param name="tileBounds">The tile-space rectangle.</param>
    /// <param name="visibleWorldArea">The camera's visible world rectangle.</param>
    /// <returns>The rectangle consumed by the scaled world sprite batch.</returns>
    internal static Rectangle GetViewBounds(
        Rectangle tileBounds,
        Rectangle visibleWorldArea) =>
        new(
            tileBounds.X * MapTile.WidthInPixels - visibleWorldArea.X,
            tileBounds.Y * MapTile.HeightInPixels - visibleWorldArea.Y,
            tileBounds.Width * MapTile.WidthInPixels,
            tileBounds.Height * MapTile.HeightInPixels);

    /// <summary>Gets a tile's camera-relative center in world pixels.</summary>
    /// <param name="tile">The tile to convert.</param>
    /// <param name="visibleWorldArea">The camera's visible world rectangle.</param>
    /// <returns>The point consumed by the scaled world sprite batch.</returns>
    internal static Vector2 GetViewCenter(Point tile, Rectangle visibleWorldArea) =>
        new(
            tile.X * MapTile.WidthInPixels - visibleWorldArea.X,
            tile.Y * MapTile.HeightInPixels - visibleWorldArea.Y);
}
