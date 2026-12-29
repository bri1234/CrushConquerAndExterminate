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

using GameApp.Application;
using GameApp.BuildingInteraction;
using GameApp.GameScreen;
using GameApp.Networking;
using GameApp.UI;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Everything one drawn match frame is composed from.
/// </summary>
/// <param name="Session">The session whose match is on screen.</param>
/// <param name="Map">The renderable level the match is played on.</param>
/// <param name="Camera">The camera the map is drawn through.</param>
/// <param name="PointerPosition">The position the cursor is drawn at.</param>
/// <param name="CursorMode">The cursor the current interaction state asks for.</param>
/// <param name="ShowDebugOverlay">Whether the diagnostic overlays are drawn.</param>
/// <param name="PlacementPlannerOverlay">The immutable placement-planner debug data.</param>
/// <param name="PerformanceMetrics">The frame timings shown by the debug overlay.</param>
/// <param name="PlacementPreview">The building preview under the cursor, if any.</param>
/// <param name="SelectedEntityStatuses">The presentation state of every selected entity.</param>
/// <param name="EntitySelectionRectangle">The drag-selection rectangle, if one is open.</param>
/// <param name="TargetSelectionFeedback">The confirmation of the most recent order, if any.</param>
/// <param name="AnimationElapsedTime">The deterministic time animations are played at.</param>
/// <param name="MinimapSize">The minimap size confirmed in the settings dialog.</param>
/// <param name="Metrics">The viewport and interface scale of the frame.</param>
/// <remarks>
/// These values belong to one frame and are always passed together. Naming them once here is
/// what keeps the renderer's entry point readable: as a long positional list a caller could swap
/// two values of the same type without anything noticing.
/// </remarks>
internal sealed record MatchFrameView(
    MultiplayerSession Session,
    RenderableLevel Map,
    GameMapCamera Camera,
    Point PointerPosition,
    GameCursorMode CursorMode,
    bool ShowDebugOverlay,
    PlacementPlannerDebugOverlay? PlacementPlannerOverlay,
    FramePerformanceMetrics PerformanceMetrics,
    BuildingPlacementPreview? PlacementPreview,
    IReadOnlyList<EntitySelectionStatus> SelectedEntityStatuses,
    Rectangle? EntitySelectionRectangle,
    TargetSelectionFeedback? TargetSelectionFeedback,
    TimeSpan AnimationElapsedTime,
    MinimapSize MinimapSize,
    UiMetrics Metrics)
{
    /// <summary>Gets the selected entities for local command hints, if available.</summary>
    internal IReadOnlySet<Guid>? SelectedIds { get; init; }
}
