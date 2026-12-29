/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameApp.GameScreen;
using GameApp.Sidebar;
using GameApp.UI;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameApp.Multiplayer;

/// <summary>
/// Places the minimap and converts between world positions and minimap pixels.
/// </summary>
internal static class MinimapLayout
{
    /// <summary>The frame drawn around the minimap, in reference pixels.</summary>
    internal const int BorderThickness = 2;

    /// <summary>The distance between the frame and the viewport edges, in reference pixels.</summary>
    internal const int Margin = 2;

    /// <summary>
    /// Gets how many reference pixels one map tile occupies at one size.
    /// </summary>
    /// <param name="size">The selected minimap size.</param>
    /// <returns>The pixels per tile, from one through five.</returns>
    internal static int GetPixelsPerTile(MinimapSize size) => size switch
    {
        MinimapSize.Tiny => 1,
        MinimapSize.Small => 2,
        MinimapSize.Normal => 3,
        MinimapSize.Large => 4,
        MinimapSize.Huge => 5,
        _ => throw new ArgumentOutOfRangeException(nameof(size)),
    };

    /// <summary>
    /// Gets the size of the drawn map area in reference pixels.
    /// </summary>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="size">The selected minimap size.</param>
    /// <returns>The content size without the surrounding frame.</returns>
    internal static Point GetContentSizeInReferencePixels(GameLevel level, MinimapSize size)
    {
        ArgumentNullException.ThrowIfNull(level);
        Rectangle world = MultiplayerMapRules.GetVisibleWorldBounds(level);
        int pixelsPerTile = GetPixelsPerTile(size);
        return new Point(
            checked(world.Width / MapTile.WidthInPixels * pixelsPerTile),
            checked(world.Height / MapTile.HeightInPixels * pixelsPerTile));
    }

    /// <summary>
    /// Gets the largest selected size whose panel still fits into the map viewport.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="requestedSize">The size the player selected.</param>
    /// <returns>The size actually used for this map and window.</returns>
    internal static MinimapSize GetEffectiveSize(
        UiMetrics metrics,
        GameLevel level,
        MinimapSize requestedSize)
    {
        ArgumentNullException.ThrowIfNull(level);
        Rectangle mapViewport = GameSidebarRenderer.GetMapViewportBounds(metrics);
        for (MinimapSize size = requestedSize; size > MinimapSize.Tiny; size--)
        {
            Point panel = GetPanelSize(metrics, level, size);
            if (panel.X <= mapViewport.Width && panel.Y <= mapViewport.Height)
            {
                return size;
            }
        }

        return MinimapSize.Tiny;
    }

    /// <summary>
    /// Gets the bounds of the minimap panel including its frame.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="size">The effective minimap size.</param>
    /// <returns>The panel rectangle in screen coordinates.</returns>
    internal static Rectangle GetPanelBounds(
        UiMetrics metrics,
        GameLevel level,
        MinimapSize size)
    {
        Point panel = GetPanelSize(metrics, level, size);
        int margin = metrics.ScalePixels(Margin);
        return new Rectangle(
            metrics.Viewport.X + margin,
            metrics.Viewport.Y + metrics.Viewport.Height - margin - panel.Y,
            panel.X,
            panel.Y);
    }

    /// <summary>
    /// Gets the bounds of the drawn map area inside the minimap frame.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="size">The effective minimap size.</param>
    /// <returns>The content rectangle in screen coordinates.</returns>
    internal static Rectangle GetContentBounds(
        UiMetrics metrics,
        GameLevel level,
        MinimapSize size)
    {
        Rectangle panel = GetPanelBounds(metrics, level, size);
        int border = metrics.ScalePixels(BorderThickness);
        return new Rectangle(
            panel.X + border,
            panel.Y + border,
            panel.Width - 2 * border,
            panel.Height - 2 * border);
    }

    /// <summary>
    /// Gets the screen rectangle of one entity's dot.
    /// </summary>
    /// <param name="contentBounds">The drawn map area of the minimap.</param>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="position">The entity's world position.</param>
    /// <returns>The dot rectangle, or <see langword="null"/> outside the drawn area.</returns>
    internal static Rectangle? GetDotBounds(
        Rectangle contentBounds,
        GameLevel level,
        FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(level);
        Rectangle world = MultiplayerMapRules.GetVisibleWorldBounds(level);
        var tileOrigin = new Point(
            SnapToTile(position.X, MapTile.WidthInPixels),
            SnapToTile(position.Y, MapTile.HeightInPixels));
        if (!world.Contains(tileOrigin))
        {
            return null;
        }

        Point topLeft = ToScreen(contentBounds, world, tileOrigin);
        var bounds = new Rectangle(
            topLeft.X,
            topLeft.Y,
            Math.Max(1, contentBounds.Width * MapTile.WidthInPixels / world.Width),
            Math.Max(1, contentBounds.Height * MapTile.HeightInPixels / world.Height));
        Rectangle clipped = Rectangle.Intersect(bounds, contentBounds);
        return clipped.Width > 0 && clipped.Height > 0 ? clipped : null;
    }

    /// <summary>
    /// Gets the screen rectangle the camera currently shows.
    /// </summary>
    /// <param name="contentBounds">The drawn map area of the minimap.</param>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="visibleWorldArea">The world rectangle the map viewport shows.</param>
    /// <returns>The camera rectangle in screen coordinates.</returns>
    internal static Rectangle GetViewportRectangle(
        Rectangle contentBounds,
        GameLevel level,
        Rectangle visibleWorldArea)
    {
        ArgumentNullException.ThrowIfNull(level);
        Rectangle world = MultiplayerMapRules.GetVisibleWorldBounds(level);
        Point topLeft = ToScreen(contentBounds, world, visibleWorldArea.Location);
        Point bottomRight = ToScreen(
            contentBounds,
            world,
            new Point(visibleWorldArea.Right, visibleWorldArea.Bottom));
        var rectangle = new Rectangle(
            topLeft.X,
            topLeft.Y,
            Math.Max(1, bottomRight.X - topLeft.X),
            Math.Max(1, bottomRight.Y - topLeft.Y));
        return Rectangle.Intersect(rectangle, contentBounds);
    }

    /// <summary>
    /// Gets the world position a click inside the minimap points at.
    /// </summary>
    /// <param name="contentBounds">The drawn map area of the minimap.</param>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="screenPosition">The clicked screen position.</param>
    /// <returns>The world position, clamped to the drawn map area.</returns>
    internal static Point GetWorldPosition(
        Rectangle contentBounds,
        GameLevel level,
        Point screenPosition)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (contentBounds.Width <= 0 || contentBounds.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(contentBounds));
        }

        Rectangle world = MultiplayerMapRules.GetVisibleWorldBounds(level);
        int offsetX = Math.Clamp(screenPosition.X - contentBounds.X, 0, contentBounds.Width - 1);
        int offsetY = Math.Clamp(screenPosition.Y - contentBounds.Y, 0, contentBounds.Height - 1);
        return new Point(
            world.X + (int)((long)offsetX * world.Width / contentBounds.Width),
            world.Y + (int)((long)offsetY * world.Height / contentBounds.Height));
    }

    /// <summary>
    /// Gets the panel size including its frame, in screen pixels.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="size">The minimap size to measure.</param>
    /// <returns>The panel size in screen pixels.</returns>
    private static Point GetPanelSize(UiMetrics metrics, GameLevel level, MinimapSize size)
    {
        Point content = GetContentSizeInReferencePixels(level, size);
        int border = metrics.ScalePixels(BorderThickness);
        return new Point(
            metrics.ScalePixels(content.X) + 2 * border,
            metrics.ScalePixels(content.Y) + 2 * border);
    }

    /// <summary>
    /// Maps one world position into the drawn map area.
    /// </summary>
    /// <param name="contentBounds">The drawn map area of the minimap.</param>
    /// <param name="world">The world rectangle the minimap covers.</param>
    /// <param name="worldPosition">The world position to map.</param>
    /// <returns>The screen position.</returns>
    private static Point ToScreen(Rectangle contentBounds, Rectangle world, Point worldPosition) =>
        new(
            contentBounds.X + (int)((long)(worldPosition.X - world.X) * contentBounds.Width / world.Width),
            contentBounds.Y + (int)((long)(worldPosition.Y - world.Y) * contentBounds.Height / world.Height));

    /// <summary>
    /// Rounds one deterministic world coordinate down to its tile origin.
    /// </summary>
    /// <param name="coordinate">The world coordinate.</param>
    /// <param name="tileSizeInPixels">The tile size along the same axis.</param>
    /// <returns>The world coordinate of the containing tile's upper left corner.</returns>
    private static int SnapToTile(Fixed64 coordinate, int tileSizeInPixels) =>
        (int)(coordinate.RawValue >> Fixed64.FractionalBits) / tileSizeInPixels * tileSizeInPixels;
}
