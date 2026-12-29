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

using GameApp.UI;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>
/// Stores and updates the camera used to display a game map.
/// </summary>
internal sealed class GameMapCamera
{
    internal const float MinimumZoom = 0.25f;
    internal const float MaximumZoom = 4f;
    private const float ZoomStep = 1.2f;
    private const float ViewportDragSpeed = 2f;
    private float _displayScale = 1f;

    /// <summary>
    /// Gets the upper-left visible position in world pixels.
    /// </summary>
    internal Vector2 Position
    {
        get; private set;
    }

    /// <summary>
    /// Gets the current map zoom factor.
    /// </summary>
    internal float Zoom => _displayScale * UserZoom;

    /// <summary>
    /// Gets the player-controlled zoom relative to the DPI-scaled default.
    /// </summary>
    internal float UserZoom { get; private set; } = 1f;

    /// <summary>
    /// Restores the default camera position and display-scaled zoom factor.
    /// </summary>
    internal void Reset(float displayScale = 1f)
    {
        SetDisplayScaleValue(displayScale);
        Position = Vector2.Zero;
        UserZoom = 1f;
    }

    /// <summary>
    /// Updates the physical-pixel display scale while retaining the camera's relative zoom.
    /// </summary>
    /// <param name="displayScale">The positive DPI scale relative to 96 DPI.</param>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <param name="viewportSize">The viewport size in screen pixels.</param>
    internal void UpdateDisplayScale(
        float displayScale,
        Rectangle worldBounds,
        Point viewportSize)
    {
        if (MathF.Abs(displayScale - _displayScale) < 0.001f)
        {
            return;
        }

        Vector2 focusPosition = viewportSize.ToVector2() / 2f;
        Vector2 worldUnderFocus = Position + focusPosition / Zoom;
        SetDisplayScaleValue(displayScale);
        Position = worldUnderFocus - focusPosition / Zoom;
        Clamp(worldBounds, viewportSize);
    }

    /// <summary>
    /// Changes the zoom around a screen-space focus point.
    /// </summary>
    /// <param name="wheelSteps">The signed number of mouse-wheel steps.</param>
    /// <param name="focusPosition">The screen-space zoom focus.</param>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <param name="viewportSize">The viewport size in screen pixels.</param>
    internal void ZoomBy(
        float wheelSteps,
        Vector2 focusPosition,
        Rectangle worldBounds,
        Point viewportSize)
    {
        SetUserZoom(
            Math.Clamp(
                UserZoom * MathF.Pow(ZoomStep, wheelSteps),
                MinimumZoom,
                MaximumZoom),
            focusPosition,
            worldBounds,
            viewportSize);
    }

    /// <summary>
    /// Restores the display-scaled default zoom around a screen-space focus point.
    /// </summary>
    /// <param name="focusPosition">The screen-space zoom focus.</param>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <param name="viewportSize">The viewport size in screen pixels.</param>
    internal void ResetZoom(
        Vector2 focusPosition,
        Rectangle worldBounds,
        Point viewportSize)
    {
        SetUserZoom(
            1f,
            focusPosition,
            worldBounds,
            viewportSize);
    }

    /// <summary>
    /// Moves the visible map according to the selected drag behavior.
    /// </summary>
    /// <param name="screenDelta">The mouse movement in screen pixels.</param>
    /// <param name="dragMode">The selected viewport or landscape movement behavior.</param>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <param name="viewportSize">The viewport size in screen pixels.</param>
    internal void Pan(
        Vector2 screenDelta,
        MapDragMode dragMode,
        Rectangle worldBounds,
        Point viewportSize)
    {
        float movementFactor = dragMode == MapDragMode.MoveViewport
            ? ViewportDragSpeed
            : -1f;
        Position += screenDelta / Zoom * movementFactor;
        Clamp(worldBounds, viewportSize);
    }

    /// <summary>
    /// Centers the visible map area on one world position and clamps it to the map edges.
    /// </summary>
    /// <param name="worldPosition">The world position to place at the viewport center.</param>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <param name="viewportSize">The viewport size in screen pixels.</param>
    internal void CenterOn(
        Vector2 worldPosition,
        Rectangle worldBounds,
        Point viewportSize)
    {
        Clamp(worldBounds, viewportSize);
        float visibleWidth = Math.Max(1, viewportSize.X) / Zoom;
        float visibleHeight = Math.Max(1, viewportSize.Y) / Zoom;
        Position = worldPosition - new Vector2(visibleWidth / 2f, visibleHeight / 2f);
        Clamp(worldBounds, viewportSize);
    }

    /// <summary>
    /// Restricts the current camera position and zoom to the visible world bounds.
    /// </summary>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <param name="viewportSize">The viewport size in screen pixels.</param>
    internal void Clamp(Rectangle worldBounds, Point viewportSize)
    {
        float visibleWidth = Math.Max(1, viewportSize.X) / Zoom;
        float visibleHeight = Math.Max(1, viewportSize.Y) / Zoom;
        Position = new Vector2(
            Math.Clamp(
                Position.X,
                worldBounds.Left,
                Math.Max(worldBounds.Left, worldBounds.Right - visibleWidth)),
            Math.Clamp(
                Position.Y,
                worldBounds.Top,
                Math.Max(worldBounds.Top, worldBounds.Bottom - visibleHeight)));
    }

    /// <summary>
    /// Calculates the integer world rectangle required to fill a viewport.
    /// </summary>
    /// <param name="viewportSize">The viewport size in screen pixels.</param>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <returns>The visible rectangle in world pixels.</returns>
    internal Rectangle GetVisibleWorldArea(Point viewportSize, Rectangle worldBounds)
    {
        int width = Math.Min(
            worldBounds.Width,
            Math.Max(1, (int)MathF.Ceiling(Math.Max(1, viewportSize.X) / Zoom)));
        int height = Math.Min(
            worldBounds.Height,
            Math.Max(1, (int)MathF.Ceiling(Math.Max(1, viewportSize.Y) / Zoom)));
        return new Rectangle(
            Math.Clamp((int)Position.X, worldBounds.Left, worldBounds.Right - width),
            Math.Clamp((int)Position.Y, worldBounds.Top, worldBounds.Bottom - height),
            width,
            height);
    }

    /// <summary>
    /// Applies an absolute user zoom while retaining the world point below the focus.
    /// </summary>
    /// <param name="newUserZoom">The new player-controlled zoom factor.</param>
    /// <param name="focusPosition">The screen-space zoom focus.</param>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <param name="viewportSize">The viewport size in screen pixels.</param>
    private void SetUserZoom(
        float newUserZoom,
        Vector2 focusPosition,
        Rectangle worldBounds,
        Point viewportSize)
    {
        Vector2 worldUnderFocus = Position + focusPosition / Zoom;
        UserZoom = newUserZoom;
        Position = worldUnderFocus - focusPosition / Zoom;
        Clamp(worldBounds, viewportSize);
    }

    /// <summary>
    /// Validates and stores the physical-pixel display scale.
    /// </summary>
    /// <param name="displayScale">The positive display scale.</param>
    private void SetDisplayScaleValue(float displayScale)
    {
        GameDisplayScale.Validate(displayScale);
        _displayScale = displayScale;
    }
}
