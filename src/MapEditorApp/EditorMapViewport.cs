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

using System.Numerics;
using GameCoreLib.Map;
using ImGuiNET;

namespace MapEditorApp;

/// <summary>
/// Owns the editor map canvas, camera, zoom, grid, and start-position overlays.
/// </summary>
internal sealed class EditorMapViewport
{
    private const float GridSize = 32f;
    private float _zoom = 1f;
    private nint _mapTextureId;

    /// <summary>Gets the current map camera position in world pixels.</summary>
    internal Vector2 CameraPosition
    {
        get; private set;
    }

    /// <summary>Gets the current map canvas size in screen pixels.</summary>
    internal Vector2 ViewSize { get; private set; } = Vector2.One;

    /// <summary>Gets the current map zoom factor.</summary>
    internal float Zoom => _zoom;

    /// <summary>
    /// Resets the camera after loading a map.
    /// </summary>
    internal void ResetCamera() => CameraPosition = Vector2.Zero;

    /// <summary>
    /// Sets the ImGui texture identifier used by the map canvas.
    /// </summary>
    /// <param name="textureId">The registered render-target identifier.</param>
    internal void SetTexture(nint textureId) => _mapTextureId = textureId;

    /// <summary>
    /// Applies a toolbar-selected zoom value.
    /// </summary>
    /// <param name="zoom">The requested zoom factor.</param>
    internal void SetZoom(float zoom) => _zoom = Math.Clamp(zoom, 0.25f, 4f);

    /// <summary>
    /// Draws the central map canvas and its configured overlays.
    /// </summary>
    internal void Draw(
        GameLevel? level,
        bool showGrid,
        bool showStartPositions,
        Vector2 position,
        Vector2 size)
    {
        BeginWindow(position, size);

        Vector2 canvasPosition = ImGui.GetCursorScreenPos();
        Vector2 canvasSize = ImGui.GetContentRegionAvail();
        canvasSize.X = Math.Max(canvasSize.X, 1f);
        canvasSize.Y = Math.Max(canvasSize.Y, 1f);
        ViewSize = canvasSize;

        ImDrawListPtr drawList = ImGui.GetWindowDrawList();
        Vector2 canvasEnd = canvasPosition + canvasSize;
        if (level is not null && _mapTextureId != nint.Zero)
        {
            ImGui.Image(_mapTextureId, canvasSize);
        }
        else
        {
            drawList.AddRectFilled(
                canvasPosition,
                canvasEnd,
                ImGui.GetColorU32(new Vector4(0.08f, 0.09f, 0.11f, 1f)));
        }

        if (showGrid)
        {
            DrawGrid(drawList, canvasPosition, canvasEnd);
        }

        if (showStartPositions && level is not null)
        {
            DrawStartPositions(drawList, level, canvasPosition, canvasEnd);
        }

        if (level is null)
        {
            drawList.AddText(
                canvasPosition + new Vector2(16f),
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                "No map loaded");
        }

        ImGui.SetCursorScreenPos(canvasPosition);
        ImGui.InvisibleButton("MapCanvas", canvasSize);
        UpdateCamera(level, canvasPosition);
        ImGui.End();
    }

    /// <summary>
    /// Updates the camera from middle-mouse dragging and mouse-wheel zooming.
    /// </summary>
    private void UpdateCamera(GameLevel? level, Vector2 canvasPosition)
    {
        if (level is null)
        {
            return;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        bool isHovered = ImGui.IsItemHovered();
        if (isHovered && ImGui.IsMouseDragging(ImGuiMouseButton.Middle))
        {
            CameraPosition -= io.MouseDelta / _zoom;
        }

        if (isHovered && io.MouseWheel != 0f)
        {
            float oldZoom = _zoom;
            float newZoom = Math.Clamp(oldZoom * MathF.Pow(1.2f, io.MouseWheel), 0.25f, 4f);
            Vector2 mouseOnCanvas = io.MousePos - canvasPosition;
            Vector2 worldUnderMouse = CameraPosition + mouseOnCanvas / oldZoom;
            _zoom = newZoom;
            CameraPosition = worldUnderMouse - mouseOnCanvas / newZoom;
        }

        float visibleWidth = ViewSize.X / _zoom;
        float visibleHeight = ViewSize.Y / _zoom;
        CameraPosition = new Vector2(
            Math.Clamp(CameraPosition.X, 0f, Math.Max(0f, level.Map.WidthInPixels - visibleWidth)),
            Math.Clamp(CameraPosition.Y, 0f, Math.Max(0f, level.Map.HeightInPixels - visibleHeight)));
    }

    /// <summary>
    /// Draws the map grid inside the canvas bounds.
    /// </summary>
    private void DrawGrid(ImDrawListPtr drawList, Vector2 start, Vector2 end)
    {
        float spacing = GridSize * _zoom;
        uint color = ImGui.GetColorU32(new Vector4(0.75f, 0.75f, 0.75f, 0.65f));
        float firstX = start.X - CameraPosition.X % GridSize * _zoom;
        float firstY = start.Y - CameraPosition.Y % GridSize * _zoom;
        for (float x = firstX; x < end.X; x += spacing)
        {
            drawList.AddLine(new Vector2(x, start.Y), new Vector2(x, end.Y), color);
        }

        for (float y = firstY; y < end.Y; y += spacing)
        {
            drawList.AddLine(new Vector2(start.X, y), new Vector2(end.X, y), color);
        }
    }

    /// <summary>
    /// Draws numbered player start-position markers over the map canvas.
    /// </summary>
    private void DrawStartPositions(
        ImDrawListPtr drawList,
        GameLevel level,
        Vector2 start,
        Vector2 end)
    {
        const float MarkerRadius = 12f;
        uint markerColor = ImGui.GetColorU32(new Vector4(1f, 0.60f, 0.10f, 0.95f));
        uint borderColor = ImGui.GetColorU32(new Vector4(0.15f, 0.10f, 0.03f, 1f));
        uint textColor = ImGui.GetColorU32(new Vector4(0.10f, 0.07f, 0.02f, 1f));
        drawList.PushClipRect(start, end, true);

        for (int index = 0; index < level.StartPositions.Count; index++)
        {
            StartPosition startPosition = level.StartPositions[index];
            var worldPosition = new Vector2(startPosition.PosX, startPosition.PosY);
            Vector2 screenPosition = start + (worldPosition - CameraPosition) * _zoom;
            if (screenPosition.X < start.X - MarkerRadius ||
                screenPosition.Y < start.Y - MarkerRadius ||
                screenPosition.X > end.X + MarkerRadius ||
                screenPosition.Y > end.Y + MarkerRadius)
            {
                continue;
            }

            drawList.AddCircleFilled(screenPosition, MarkerRadius, markerColor);
            drawList.AddCircle(screenPosition, MarkerRadius, borderColor, 0, 2f);
            string label = (index + 1).ToString();
            Vector2 labelSize = ImGui.CalcTextSize(label);
            drawList.AddText(screenPosition - labelSize / 2f, textColor, label);
        }

        drawList.PopClipRect();
    }

    /// <summary>
    /// Begins the fixed-position map window.
    /// </summary>
    private static void BeginWindow(Vector2 position, Vector2 size)
    {
        ImGui.SetNextWindowPos(position);
        ImGui.SetNextWindowSize(size);
        ImGui.Begin(
            "Map View",
            ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoCollapse |
            ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.NoScrollWithMouse);
    }
}
