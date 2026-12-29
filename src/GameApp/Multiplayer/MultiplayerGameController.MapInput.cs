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

using GameApp.Audio;
using GameApp.BuildingInteraction;
using GameApp.GameScreen;
using GameApp.Networking;
using GameApp.Sidebar;
using GameApp.UI;
using GameCoreLib.Actions;
using GameCoreLib.Audio;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GameApp.Multiplayer;

/// <summary>
/// Implements the map viewport input of <see cref="MultiplayerGameController"/>:
/// dragging, zooming, edge scrolling, entity selection, hover, and target resolution.
/// </summary>
internal sealed partial class MultiplayerGameController
{
    /// <summary>
    /// Applies mouse-wheel zooming, middle-click reset, and right-button map dragging.
    /// </summary>
    private void ProcessMapInput(
        MouseState mouseState,
        MouseState previousMouseState,
        bool isActive,
        UiMetrics metrics,
        MapDragMode mapDragMode)
    {
        if (!isActive || _map is null)
        {
            EndMapDrag();
            return;
        }

        Rectangle worldBounds = MultiplayerMapRules.GetVisibleWorldBounds(_map.Level);
        Point viewportSize = GameSidebarRenderer.GetMapViewportSize(metrics);
        bool mouseIsOverMap = GameSidebarRenderer
            .GetMapViewportBounds(metrics)
            .Contains(mouseState.Position);
        _camera.UpdateDisplayScale(metrics.Scale, worldBounds, viewportSize);
        _camera.Clamp(worldBounds, viewportSize);

        if (ProcessMinimapInput(mouseState, worldBounds, viewportSize, metrics))
        {
            EndMapDrag();
            return;
        }

        bool rightButtonPressed = mouseState.RightButton == ButtonState.Pressed;
        if (!rightButtonPressed)
        {
            _isMapDragSuppressedUntilRightRelease = false;
        }

        bool wasDragging = _isMapDragging;
        if (rightButtonPressed &&
            !wasDragging &&
            !_isMapDragSuppressedUntilRightRelease &&
            mouseIsOverMap)
        {
            _isMapDragging = true;
            _hasMapDragMoved = false;
            _mapDragAnchor = mouseState.Position;
        }
        else if (!rightButtonPressed)
        {
            if (wasDragging)
            {
                Point releaseDelta = mapDragMode == MapDragMode.MoveViewport
                    ? mouseState.Position - _mapDragAnchor
                    : mouseState.Position - previousMouseState.Position;
                _hasMapDragMoved |= releaseDelta.X != 0 || releaseDelta.Y != 0;
            }

            bool clearSelection = wasDragging && !_hasMapDragMoved;
            EndMapDrag();
            if (clearSelection)
            {
                _selectedEntityIds.Clear();
            }
        }

        int wheelDelta = mouseState.ScrollWheelValue - previousMouseState.ScrollWheelValue;
        if (wheelDelta != 0 && mouseIsOverMap)
        {
            _camera.ZoomBy(
                wheelDelta / MouseWheelDeltaPerStep,
                mouseState.Position.ToVector2(),
                worldBounds,
                viewportSize);
        }

        bool middleMouseClicked = mouseState.MiddleButton == ButtonState.Pressed &&
            previousMouseState.MiddleButton == ButtonState.Released;
        if (middleMouseClicked && mouseIsOverMap)
        {
            _camera.ResetZoom(mouseState.Position.ToVector2(), worldBounds, viewportSize);
        }

        if (_isMapDragging && wasDragging)
        {
            Point dragDeltaPixels = mapDragMode == MapDragMode.MoveViewport
                ? mouseState.Position - _mapDragAnchor
                : mouseState.Position - previousMouseState.Position;
            _hasMapDragMoved |= dragDeltaPixels.X != 0 || dragDeltaPixels.Y != 0;
            _camera.Pan(dragDeltaPixels.ToVector2(), mapDragMode, worldBounds, viewportSize);

            if (mapDragMode == MapDragMode.MoveViewport && mouseState.Position != _mapDragAnchor)
            {
                Mouse.SetPosition(_mapDragAnchor.X, _mapDragAnchor.Y);
            }
        }
    }

    /// <summary>
    /// Moves the camera while the left button drags the minimap.
    /// </summary>
    /// <param name="mouseState">The mouse state of the current frame.</param>
    /// <param name="worldBounds">The world rectangle that may be displayed.</param>
    /// <param name="viewportSize">The map viewport size in screen pixels.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>Whether the minimap owns the mouse this frame.</returns>
    private bool ProcessMinimapInput(
        MouseState mouseState,
        Rectangle worldBounds,
        Point viewportSize,
        UiMetrics metrics)
    {
        if (mouseState.LeftButton != ButtonState.Pressed)
        {
            _isMinimapDragging = false;
            return false;
        }

        if (!_isMinimapDragging && !IsMinimapPress(mouseState.Position, metrics))
        {
            return false;
        }

        _isMinimapDragging = true;
        if (TryGetMinimapWorldPosition(mouseState.Position, metrics) is Point worldPosition)
        {
            _camera.CenterOn(worldPosition.ToVector2(), worldBounds, viewportSize);
        }

        return true;
    }

    /// <summary>
    /// Determines whether a press landed on the visible minimap.
    /// </summary>
    /// <param name="screenPosition">The pressed screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>Whether the minimap answers the press.</returns>
    private bool IsMinimapPress(Point screenPosition, UiMetrics metrics) =>
        TryGetMinimapWorldPosition(screenPosition, metrics) is not null;

    /// <summary>
    /// Gets the world position a minimap press points at.
    /// </summary>
    /// <param name="screenPosition">The pressed screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The world position, or <see langword="null"/> outside the minimap.</returns>
    private Point? TryGetMinimapWorldPosition(Point screenPosition, UiMetrics metrics)
    {
        if (_renderer?.IsMinimapVisible != true || _map is null)
        {
            return null;
        }

        MinimapSize size = MinimapLayout.GetEffectiveSize(
            metrics,
            _map.Level,
            _minimapSize);
        return MinimapLayout.GetPanelBounds(metrics, _map.Level, size).Contains(screenPosition)
            ? MinimapLayout.GetWorldPosition(
                MinimapLayout.GetContentBounds(metrics, _map.Level, size),
                _map.Level,
                screenPosition)
            : null;
    }

    /// <summary>
    /// Starts a click or drag selection gesture inside the map viewport.
    /// </summary>
    private void BeginEntitySelection(Point screenPosition, UiMetrics metrics)
    {
        _entitySelectionAnchor = EntitySelectionRectangle.ClampToBounds(
            screenPosition,
            GameSidebarRenderer.GetMapViewportBounds(metrics));
        _entitySelectionCurrent = _entitySelectionAnchor;
        _isEntitySelectionActive = true;
    }

    /// <summary>
    /// Updates an active selection gesture and applies it when the left button is released.
    /// </summary>
    private void UpdateEntitySelection(
        MouseState mouseState,
        KeyboardEdge keyboard,
        bool isActive,
        UiMetrics metrics,
        TimeSpan animationElapsedTime)
    {
        if (!_isEntitySelectionActive)
        {
            return;
        }

        if (!isActive || _session?.State is null || _map is null)
        {
            CancelEntitySelection();
            return;
        }

        _entitySelectionCurrent = EntitySelectionRectangle.ClampToBounds(
            mouseState.Position,
            GameSidebarRenderer.GetMapViewportBounds(metrics));
        if (mouseState.LeftButton == ButtonState.Pressed)
        {
            return;
        }

        IReadOnlyList<GameEntity> entities = GetVisibleEntities();
        _preparedUnitAction = null;
        if (EntitySelectionRectangle.IsDrag(_entitySelectionAnchor, _entitySelectionCurrent))
        {
            ApplyRectangleSelection(entities, keyboard.IsShiftDown, metrics);
        }
        else
        {
            ApplyClickSelection(entities, keyboard, metrics, animationElapsedTime);
        }

        CancelEntitySelection();
    }

    /// <summary>Applies the released selection rectangle, extending the selection while Shift is held.</summary>
    private void ApplyRectangleSelection(IReadOnlyList<GameEntity> entities, bool extendSelection, UiMetrics metrics)
    {
        if (!extendSelection)
        {
            _selectedEntityIds.Clear();
        }

        Rectangle worldSelection = EntitySelectionRectangle.CreateInclusiveBounds(
            GetWorldPosition(_entitySelectionAnchor, metrics),
            GetWorldPosition(_entitySelectionCurrent, metrics));
        foreach (GameEntity entity in EntitySelectionHitTester.FindIntersecting(entities, worldSelection))
        {
            _selectedEntityIds.Add(entity.Id);
        }

        RequestUnitVoice(UnitVoiceKind.Selected);
    }

    /// <summary>Processes a released click in order: Shift actions, unloading, unit actions, selection, and movement.</summary>
    private void ApplyClickSelection(
        IReadOnlyList<GameEntity> entities,
        KeyboardEdge keyboard,
        UiMetrics metrics,
        TimeSpan animationElapsedTime)
    {
        Point worldPosition = GetWorldPosition(_entitySelectionAnchor, metrics);
        if (TryProcessShiftSelectionClick(entities, worldPosition, keyboard, animationElapsedTime))
        {
            return;
        }

        // Unloading precedes unit actions so a double-click cannot become a boarding order.
        if (!keyboard.IsAltDown &&
            TryUnloadDoubleClickedTransport(entities, worldPosition, animationElapsedTime))
        {
            return;
        }

        if (TryPrepareSelectedUnitAction(entities, worldPosition, keyboard.IsAltDown))
        {
            return;
        }

        if (EntitySelectionHitTester.FindTopmost(entities, worldPosition) is GameEntity selectedEntity)
        {
            _selectedEntityIds.Clear();
            _selectedEntityIds.Add(selectedEntity.Id);
            RequestUnitVoice(UnitVoiceKind.Selected);
        }
        else if (!TryIssueSelectedUnitMove(_entitySelectionCurrent, metrics, animationElapsedTime))
        {
            _selectedEntityIds.Clear();
        }
    }

    /// <summary>Handles Shift-click as a rally point, selection toggle, or route stop, with Alt taking precedence.</summary>
    /// <returns>Whether the click was consumed and must not issue another action.</returns>
    private bool TryProcessShiftSelectionClick(
        IReadOnlyList<GameEntity> entities,
        Point worldPosition,
        KeyboardEdge keyboard,
        TimeSpan animationElapsedTime)
    {
        if (keyboard.IsAltDown || !keyboard.IsShiftDown)
        {
            return false;
        }

        if (TrySetSelectedProducerRallyPoint(entities, worldPosition, animationElapsedTime))
        {
            return true;
        }

        // Toggling an entity precedes route commands so adding to a selection never issues an order.
        if (EntitySelectionHitTester.FindTopmost(entities, worldPosition) is GameEntity toggled)
        {
            ToggleSelection(toggled);
            return true;
        }

        return TryAppendSelectedUnitRouteWaypoint(worldPosition, animationElapsedTime);
    }

    /// <summary>
    /// Adds one stop to the route of the selected units.
    /// </summary>
    /// <param name="worldPosition">The clicked world position.</param>
    /// <param name="animationElapsedTime">The elapsed presentation time.</param>
    /// <returns>Whether the click was consumed as a route stop.</returns>
    /// <remarks>
    /// The stop is spread over the selection by the same planner that spreads an ordinary move
    /// order, so a group walks its route without fighting over one tile. All of them carry the
    /// same route identifier, which is what lets the overlay draw one line for the group.
    /// </remarks>
    private bool TryAppendSelectedUnitRouteWaypoint(
        Point worldPosition,
        TimeSpan animationElapsedTime)
    {
        if (_session?.State is not LockstepGameState state)
        {
            return false;
        }

        MobileEntity[] units = state.Map.Entities
            .OfType<MobileEntity>()
            .Where(unit =>
                unit.OwnerId == _session.LocalPlayerId &&
                !unit.IsDestroyed &&
                _selectedEntityIds.Contains(unit.Id))
            .ToArray();
        if (units.Length == 0)
        {
            return false;
        }

        // Every click of one route keeps the identifier the first click created, so a route
        // stays one path however many stops the player adds to it. The identifier is decided
        // from the selection rather than from the units' own state, which the command only
        // reaches after the lockstep delay: by then the next click has long happened.
        if (!_routePathUnitIds.SetEquals(units.Select(unit => unit.Id)))
        {
            _routePathId = checked(_routePathId + 1);
            _routePathUnitIds.Clear();
            _routePathUnitIds.UnionWith(units.Select(unit => unit.Id));
        }

        _session.Commands?.SubmitRouteWaypoints(
            UnitFormationPlanner.CreateTargets(
                state.Map,
                units,
                FixedVector2.FromPixels(worldPosition.X, worldPosition.Y)),
            _routePathId);
        RequestUnitVoice(UnitVoiceKind.Ordered);
        _targetSelectionFeedback = new TargetSelectionFeedback(
            worldPosition,
            animationElapsedTime);
        return true;
    }

    /// <summary>
    /// Lets a double click on a selected loaded transporter unload it.
    /// </summary>
    /// <param name="entities">The entities the local player may interact with.</param>
    /// <param name="worldPosition">The clicked world position.</param>
    /// <param name="animationElapsedTime">The elapsed presentation time.</param>
    /// <returns>Whether the click unloaded a transporter.</returns>
    /// <remarks>
    /// The gesture is presentation only: what reaches the simulation is the ordinary unload
    /// command, so the double click cannot make two peers disagree.
    /// </remarks>
    private bool TryUnloadDoubleClickedTransport(
        IReadOnlyList<GameEntity> entities,
        Point worldPosition,
        TimeSpan animationElapsedTime)
    {
        GameEntity? clicked = EntitySelectionHitTester.FindTopmost(entities, worldPosition);
        Guid clickedId = clicked?.Id ?? Guid.Empty;
        bool isDoubleClick = clickedId != Guid.Empty &&
            clickedId == _lastClickedEntityId &&
            animationElapsedTime - _lastClickTime <= DoubleClickInterval;
        _lastClickedEntityId = clickedId;
        _lastClickTime = animationElapsedTime;
        if (!isDoubleClick || !_selectedEntityIds.Contains(clickedId))
        {
            return false;
        }

        // A finished double click must not start a third one with the next click.
        _lastClickedEntityId = Guid.Empty;
        return UnloadSelectedTransports();
    }

    /// <summary>
    /// Adds one entity to the selection, or removes it when it is already part of it.
    /// </summary>
    /// <param name="entity">The entity below the pointer.</param>
    private void ToggleSelection(GameEntity entity)
    {
        if (_selectedEntityIds.Remove(entity.Id))
        {
            return;
        }

        _selectedEntityIds.Add(entity.Id);
        RequestUnitVoice(UnitVoiceKind.Selected);
    }

    /// <summary>
    /// Sets or clears the gathering point of the selected producing building.
    /// </summary>
    /// <param name="entities">The entities of the current state.</param>
    /// <param name="worldPosition">The clicked world position.</param>
    /// <param name="animationElapsedTime">The monotonic presentation time.</param>
    /// <returns>Whether the click was consumed as a gathering-point change.</returns>
    /// <remarks>
    /// Clicking the building itself clears the point, which is the mouse equivalent of the
    /// space key. Clicking anywhere else on the map sets it.
    /// </remarks>
    private bool TrySetSelectedProducerRallyPoint(
        IReadOnlyList<GameEntity> entities,
        Point worldPosition,
        TimeSpan animationElapsedTime)
    {
        if (_session?.State is null)
        {
            return false;
        }

        Building[] producers = entities
            .OfType<Building>()
            .Where(building =>
                building.OwnerId == _session.LocalPlayerId &&
                building.ProducesMobileUnits &&
                _selectedEntityIds.Contains(building.Id))
            .OrderBy(building => building.Id)
            .ToArray();
        if (producers.Length == 0)
        {
            return false;
        }

        bool clicksOwnBuilding = EntitySelectionHitTester.FindTopmost(entities, worldPosition)
            is Building clicked && producers.Any(producer => producer.Id == clicked.Id);
        var rallyPoint = FixedVector2.FromPixels(worldPosition.X, worldPosition.Y);
        foreach (Building producer in producers)
        {
            _session.Commands?.SubmitProducerRallyPoint(producer.Id, rallyPoint, !clicksOwnBuilding);
        }

        if (!clicksOwnBuilding)
        {
            _targetSelectionFeedback = new TargetSelectionFeedback(
                worldPosition,
                animationElapsedTime);
        }

        return true;
    }

    /// <summary>
    /// Issues a formation move for selected owned units.
    /// </summary>
    private bool TryIssueSelectedUnitMove(
        Point mousePosition,
        UiMetrics metrics,
        TimeSpan animationElapsedTime)
    {
        if (_session?.State is not LockstepGameState state ||
            _map is null ||
            !GameSidebarRenderer.GetMapViewportBounds(metrics).Contains(mousePosition))
        {
            return false;
        }

        MobileEntity[] units = state.Map.Entities
            .OfType<MobileEntity>()
            .Where(unit =>
                unit.OwnerId == _session.LocalPlayerId &&
                _selectedEntityIds.Contains(unit.Id))
            .ToArray();
        if (units.Length == 0)
        {
            return false;
        }

        Point worldPosition = GetWorldPosition(mousePosition, metrics);
        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            state.Map,
            units,
            FixedVector2.FromPixels(worldPosition.X, worldPosition.Y));
        _session.Commands?.SubmitMoves(targets);
        RequestUnitVoice(UnitVoiceKind.Ordered);
        _targetSelectionFeedback = new TargetSelectionFeedback(
            worldPosition,
            animationElapsedTime);
        return true;
    }

    /// <summary>
    /// Records the spoken response the current selection owes the player.
    /// </summary>
    /// <param name="kind">The occasion the selection answers.</param>
    private void RequestUnitVoice(UnitVoiceKind kind)
    {
        if (_session?.State is not LockstepGameState state)
        {
            return;
        }

        MobileEntity[] units = state.Map.Entities
            .OfType<MobileEntity>()
            .Where(unit =>
                unit.OwnerId == _session.LocalPlayerId &&
                _selectedEntityIds.Contains(unit.Id))
            .ToArray();
        MobileEntity? speaker = Array.Find(
            units,
            unit => UnitVoiceCatalog.TryGet(unit.DefinitionId, out _));
        if (speaker is null)
        {
            return;
        }

        _pendingUnitVoice = new UnitVoiceRequest(
            kind,
            speaker.DefinitionId,
            units.Max(unit => unit.VeteranRank));
    }

    /// <summary>
    /// Resolves and stores an entity-targeted action without executing it yet.
    /// </summary>
    /// <param name="entities">The current map entities.</param>
    /// <param name="worldPosition">The clicked world position.</param>
    /// <param name="forceAttack">Whether only an explicitly forced attack may be resolved.</param>
    /// <returns>Whether the click was consumed by a valid prepared action.</returns>
    private bool TryPrepareSelectedUnitAction(
        IReadOnlyList<GameEntity> entities,
        Point worldPosition,
        bool forceAttack)
    {
        UnitActionTarget? action = ResolveSelectedUnitAction(
            entities,
            worldPosition,
            forceAttack);
        if (action is null)
        {
            return false;
        }

        _preparedUnitAction = action;
        _session?.Commands?.SubmitUnitAction(action);

        RequestUnitVoice(UnitActionVoice.GetKind(action));
        return true;
    }

    /// <summary>
    /// Converts a map-screen position to the building's aligned world anchor.
    /// </summary>
    private FixedVector2 GetSnappedWorldPosition(
        Point screenPosition,
        int buildingDefinitionId,
        UiMetrics metrics)
    {
        if (_session?.State is null)
        {
            throw new InvalidOperationException("A building position requires an active game state.");
        }

        Point worldPosition = GetWorldPosition(screenPosition, metrics);
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(buildingDefinitionId).Footprint;
        return BuildingPlacementGrid.Snap(
            worldPosition.X,
            worldPosition.Y,
            _session.State.Map.WidthInPixels,
            _session.State.Map.HeightInPixels,
            footprint);
    }

    /// <summary>
    /// Updates the entity below the pointer.
    /// </summary>
    /// <param name="mousePosition">The pointer position in screen pixels.</param>
    /// <param name="forceAttack">Whether Alt currently requests a forced attack.</param>
    /// <param name="isActive">Whether the game screen owns the input.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void UpdateEntityHover(
        Point mousePosition,
        bool forceAttack,
        bool isActive,
        UiMetrics metrics)
    {
        _hoveredEntityId = null;
        _hoveredOilPatchId = null;
        _hoveredHeadquartersDeploymentId = null;
        _hoveredRecycleStructureId = null;
        _hoveredBuildingUpgrade = null;
        _hoveredUnitAction = null;
        _isMoveTargetCursorVisible = false;
        bool canHoverEntity = isActive &&
            !_isMapDragging &&
            !_isEntitySelectionActive &&
            _pendingBuildingDefinitionId is null &&
            _session?.State is not null &&
            _map is not null &&
            GameSidebarRenderer.GetMapViewportBounds(metrics).Contains(mousePosition) &&
            !IsMinimapPress(mousePosition, metrics);
        if (canHoverEntity)
        {
            MultiplayerSession session = _session!;
            LockstepGameState state = session.State!;
            Point worldPosition = GetWorldPosition(mousePosition, metrics);
            IReadOnlyList<GameEntity> entities = GetVisibleEntities();
            if (_renderer?.IsRecycleModeActive == true)
            {
                _hoveredRecycleStructureId = BuildingRecycleTargetResolver.Resolve(
                    state.Map,
                    session.LocalPlayerId,
                    worldPosition)?.Id;
                return;
            }

            _hoveredBuildingUpgrade = ResolveBuildingUpgradeTarget(worldPosition);
            if (_hoveredBuildingUpgrade is not null)
            {
                return;
            }

            _hoveredHeadquartersDeploymentId = HeadquartersDeploymentTargetResolver.Resolve(
                state.Map,
                session.LocalPlayerId,
                worldPosition,
                _selectedEntityIds)?.Id;
            _hoveredUnitAction = ResolveSelectedUnitAction(
                entities,
                worldPosition,
                forceAttack);
            _hoveredOilPatchId = EntityActionTargetHitTester.FindTopmost(
                entities,
                worldPosition) is OilPatch oilPatch
                    ? oilPatch.Id
                    : null;
            _hoveredEntityId = EntitySelectionHitTester.FindTopmost(
                entities,
                worldPosition)?.Id;
            _isMoveTargetCursorVisible = _hoveredUnitAction is null &&
                _hoveredEntityId is null &&
                entities
                    .OfType<MobileEntity>()
                    .Any(unit =>
                        unit.OwnerId == session.LocalPlayerId &&
                        _selectedEntityIds.Contains(unit.Id));
        }
    }

    /// <summary>
    /// Resolves an upgrade-mode action at one world position from the current research selection.
    /// </summary>
    /// <param name="worldPosition">The pointer position in world pixels.</param>
    /// <returns>The upgrade action, or <see langword="null"/> outside upgrade mode or a building.</returns>
    private BuildingUpgradeTarget? ResolveBuildingUpgradeTarget(Point worldPosition)
    {
        if (_session?.State is not LockstepGameState state)
        {
            return null;
        }

        return BuildingUpgradeTargetResolver.Resolve(
            state.Map,
            state.Production.Players,
            state.Production.Orders,
            _session.LocalPlayerId,
            _selectedEntityIds,
            worldPosition);
    }

    /// <summary>
    /// Resolves a selected-unit action for the topmost actionable entity below the pointer.
    /// </summary>
    /// <param name="entities">The current map entities.</param>
    /// <param name="worldPosition">The pointer position in world pixels.</param>
    /// <param name="forceAttack">Whether only an explicitly forced attack may be resolved.</param>
    /// <returns>The valid selected-unit action, or <see langword="null"/>.</returns>
    private UnitActionTarget? ResolveSelectedUnitAction(
        IReadOnlyList<GameEntity> entities,
        Point worldPosition,
        bool forceAttack)
    {
        if (_session is null)
        {
            return null;
        }

        IEnumerable<GameEntity> selectedUnits = entities
            .Where(unit => _selectedEntityIds.Contains(unit.Id));
        if (EntityActionTargetHitTester.FindTopmost(entities, worldPosition) is not GameEntity target)
        {
            // Bare ground under the pointer is a target of its own once an attack is forced.
            return forceAttack
                ? UnitActionTargetResolver.ResolveGroundAttack(
                    selectedUnits,
                    _session.LocalPlayerId,
                    FixedVector2.FromPixels(worldPosition.X, worldPosition.Y))
                : null;
        }

        return forceAttack
            ? UnitActionTargetResolver.ResolveForcedAttack(
                selectedUnits,
                _session.LocalPlayerId,
                target,
                _session.State?.Match)
            : UnitActionTargetResolver.Resolve(
                selectedUnits,
                _session.LocalPlayerId,
                target,
                _session.State?.Match,
                _session.State?.Map);
    }

    /// <summary>
    /// Converts a position inside the map viewport to world pixels.
    /// </summary>
    private Point GetWorldPosition(Point screenPosition, UiMetrics metrics)
    {
        if (_map is null)
        {
            throw new InvalidOperationException("A world position requires an active map.");
        }

        Rectangle worldBounds = MultiplayerMapRules.GetVisibleWorldBounds(_map.Level);
        Rectangle visibleWorld = _camera.GetVisibleWorldArea(
            GameSidebarRenderer.GetMapViewportSize(metrics),
            worldBounds);
        Rectangle mapViewport = GameSidebarRenderer.GetMapViewportBounds(metrics);
        int worldX = visibleWorld.X +
            (int)((screenPosition.X - mapViewport.X) / _camera.Zoom);
        int worldY = visibleWorld.Y +
            (int)((screenPosition.Y - mapViewport.Y) / _camera.Zoom);
        return new Point(worldX, worldY);
    }

    /// <summary>
    /// Leaves building-placement mode and restores the normal sidebar icon state.
    /// </summary>
    private void CancelBuildingPlacement()
    {
        _pendingBuildingDefinitionId = null;
        _pendingBuildingProducerId = null;
        _renderer?.SetSelectedPlacement(null);
    }

    /// <summary>
    /// Cancels the current selection gesture without changing selected entities.
    /// </summary>
    private void CancelEntitySelection() => _isEntitySelectionActive = false;

    /// <summary>
    /// Ends map dragging.
    /// </summary>
    private void EndMapDrag()
    {
        _isMapDragging = false;
        _hasMapDragMoved = false;
    }
}
