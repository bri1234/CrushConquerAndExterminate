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
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies map-camera zooming, panning, and boundary handling.
/// </summary>
public sealed class GameMapCameraTests
{
    private static readonly Rectangle VisibleWorldBounds = new(64, 64, 3872, 2872);
    private static readonly Point ViewportSize = new(1000, 800);

    /// <summary>
    /// Keeps the world point below the mouse stable while zooming.
    /// </summary>
    [Fact]
    public void ZoomRetainsWorldPointBelowFocus()
    {
        var camera = new GameMapCamera();
        camera.Pan(
            new Vector2(500, 400),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);
        var focus = new Vector2(300, 200);
        Vector2 worldBefore = camera.Position + focus / camera.Zoom;

        camera.ZoomBy(1f, focus, VisibleWorldBounds, ViewportSize);

        Vector2 worldAfter = camera.Position + focus / camera.Zoom;
        Assert.Equal(worldBefore.X, worldAfter.X, 3);
        Assert.Equal(worldBefore.Y, worldAfter.Y, 3);
    }

    /// <summary>
    /// Restricts wheel zooming to the configured minimum and maximum factors.
    /// </summary>
    [Fact]
    public void ZoomIsClampedToSupportedRange()
    {
        var camera = new GameMapCamera();

        var largeBounds = new Rectangle(0, 0, 10000, 10000);
        camera.ZoomBy(100f, Vector2.Zero, largeBounds, ViewportSize);
        Assert.Equal(GameMapCamera.MaximumZoom, camera.Zoom);

        camera.ZoomBy(-200f, Vector2.Zero, largeBounds, ViewportSize);
        Assert.Equal(GameMapCamera.MinimumZoom, camera.Zoom);
    }

    /// <summary>
    /// Restores an exact zoom factor of one around the requested focus point.
    /// </summary>
    [Fact]
    public void ResetZoomRestoresOneAndRetainsFocus()
    {
        var camera = new GameMapCamera();
        var focus = new Vector2(250, 150);
        camera.Pan(
            new Vector2(400, 300),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);
        camera.ZoomBy(3f, focus, VisibleWorldBounds, ViewportSize);
        Vector2 worldBefore = camera.Position + focus / camera.Zoom;

        camera.ResetZoom(focus, VisibleWorldBounds, ViewportSize);

        Vector2 worldAfter = camera.Position + focus / camera.Zoom;
        Assert.Equal(1f, camera.Zoom);
        Assert.Equal(worldBefore.X, worldAfter.X, 3);
        Assert.Equal(worldBefore.Y, worldAfter.Y, 3);
    }

    /// <summary>
    /// Converts a viewport drag at double speed while accounting for the current zoom.
    /// </summary>
    [Fact]
    public void ViewportPanUsesDoubleSpeedAndAccountsForZoomFactor()
    {
        var camera = new GameMapCamera();
        float stepsToDoubleZoom = MathF.Log(2f) / MathF.Log(1.2f);
        camera.ZoomBy(stepsToDoubleZoom, Vector2.Zero, VisibleWorldBounds, ViewportSize);
        Vector2 positionBeforePan = camera.Position;

        camera.Pan(
            new Vector2(100, 50),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);

        Assert.Equal(100f, camera.Position.X - positionBeforePan.X, 3);
        Assert.Equal(50f, camera.Position.Y - positionBeforePan.Y, 3);
    }

    /// <summary>
    /// Moves the camera oppositely when landscape movement is selected.
    /// </summary>
    [Fact]
    public void LandscapeDragUsesOppositeDirection()
    {
        var camera = new GameMapCamera();
        camera.Pan(
            new Vector2(500, 400),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);

        camera.Pan(
            new Vector2(100, 50),
            MapDragMode.MoveLandscape,
            VisibleWorldBounds,
            ViewportSize);

        Assert.Equal(900f, camera.Position.X);
        Assert.Equal(750f, camera.Position.Y);
    }

    /// <summary>
    /// Prevents panning beyond any edge of a map.
    /// </summary>
    [Fact]
    public void PanIsClampedToMapBounds()
    {
        var camera = new GameMapCamera();

        camera.Pan(
            new Vector2(10000, 10000),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);
        Assert.Equal(2936f, camera.Position.X);
        Assert.Equal(2136f, camera.Position.Y);

        camera.Pan(
            new Vector2(-10000, -10000),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);
        Assert.Equal(new Vector2(64, 64), camera.Position);
    }

    /// <summary>
    /// Places a requested start position in the center of the initial viewport.
    /// </summary>
    [Fact]
    public void CenterOnPlacesStartPositionAtViewportCenter()
    {
        var camera = new GameMapCamera();

        camera.CenterOn(
            new Vector2(2000, 1500),
            VisibleWorldBounds,
            ViewportSize);

        Assert.Equal(new Vector2(1500, 1100), camera.Position);
        Assert.Equal(
            new Rectangle(1500, 1100, ViewportSize.X, ViewportSize.Y),
            camera.GetVisibleWorldArea(ViewportSize, VisibleWorldBounds));
    }

    /// <summary>
    /// Keeps a centered start position inside the playable map near an edge.
    /// </summary>
    [Fact]
    public void CenterOnClampsAtWorldEdge()
    {
        var camera = new GameMapCamera();

        camera.CenterOn(
            new Vector2(64, 64),
            VisibleWorldBounds,
            ViewportSize);

        Assert.Equal(new Vector2(64, 64), camera.Position);
    }

    /// <summary>
    /// Keeps the camera at the visible-bounds origin when the viewport is larger.
    /// </summary>
    [Fact]
    public void SmallWorldBoundsRemainAtTheirOrigin()
    {
        var camera = new GameMapCamera();
        var smallWorldBounds = new Rectangle(64, 64, 192, 112);

        camera.Pan(
            new Vector2(500, 500),
            MapDragMode.MoveViewport,
            smallWorldBounds,
            ViewportSize);

        Assert.Equal(new Vector2(64, 64), camera.Position);
    }

    /// <summary>
    /// Keeps zoom independent from world and viewport dimensions.
    /// </summary>
    [Fact]
    public void ZoomOutDoesNotDeriveMinimumFromViewportSize()
    {
        var camera = new GameMapCamera();
        var worldBounds = new Rectangle(64, 64, 1000, 800);

        camera.ZoomBy(-100f, Vector2.Zero, worldBounds, ViewportSize);

        Assert.Equal(GameMapCamera.MinimumZoom, camera.Zoom);
        Assert.Equal(
            worldBounds,
            camera.GetVisibleWorldArea(ViewportSize, worldBounds));
    }

    /// <summary>
    /// Re-clamps the camera when a resized viewport exposes more of the map.
    /// </summary>
    [Fact]
    public void LargerViewportUpdatesCameraBounds()
    {
        var camera = new GameMapCamera();
        camera.Pan(
            new Vector2(10000, 10000),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);

        camera.Clamp(VisibleWorldBounds, new Point(2000, 1600));

        Assert.Equal(1f, camera.Zoom);
        Assert.Equal(1936f, camera.Position.X);
        Assert.Equal(1336f, camera.Position.Y);
        Assert.Equal(
            new Rectangle(1936, 1336, 2000, 1600),
            camera.GetVisibleWorldArea(new Point(2000, 1600), VisibleWorldBounds));
    }

    /// <summary>
    /// Restores both the origin and the default zoom for a new match.
    /// </summary>
    [Fact]
    public void ResetRestoresDefaultCamera()
    {
        var camera = new GameMapCamera();
        camera.ZoomBy(2f, Vector2.Zero, VisibleWorldBounds, ViewportSize);
        camera.Pan(
            new Vector2(500, 500),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);

        camera.Reset();

        Assert.Equal(Vector2.Zero, camera.Position);
        Assert.Equal(1f, camera.Zoom);
    }

    /// <summary>
    /// Uses monitor DPI while preserving the world point at the viewport center.
    /// </summary>
    [Fact]
    public void DisplayScaleChangesEffectiveZoomAndRetainsWorldCenter()
    {
        var camera = new GameMapCamera();
        var highResolutionViewport = new Point(ViewportSize.X * 3, ViewportSize.Y * 3);
        camera.Pan(
            new Vector2(500, 400),
            MapDragMode.MoveViewport,
            VisibleWorldBounds,
            ViewportSize);
        Vector2 centerBefore = camera.Position + highResolutionViewport.ToVector2() / 2f;

        camera.UpdateDisplayScale(
            3f,
            VisibleWorldBounds,
            highResolutionViewport);

        Assert.Equal(3f, camera.Zoom);
        Assert.Equal(1f, camera.UserZoom);
        Vector2 centerAfter = camera.Position +
            highResolutionViewport.ToVector2() / (2f * camera.Zoom);
        Assert.Equal(centerBefore, centerAfter);
        Assert.Equal(
            new Point(ViewportSize.X, ViewportSize.Y),
            camera.GetVisibleWorldArea(highResolutionViewport, VisibleWorldBounds).Size);
    }

    /// <summary>
    /// Preserves player zoom when the window moves to a monitor with another DPI.
    /// </summary>
    [Fact]
    public void DisplayScalePreservesUserZoom()
    {
        var camera = new GameMapCamera();
        camera.ZoomBy(2f, Vector2.Zero, VisibleWorldBounds, ViewportSize);
        float userZoom = camera.UserZoom;

        camera.UpdateDisplayScale(2f, VisibleWorldBounds, ViewportSize);

        Assert.Equal(userZoom, camera.UserZoom);
        Assert.Equal(userZoom * 2f, camera.Zoom);
    }
}
