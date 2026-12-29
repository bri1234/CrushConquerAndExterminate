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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GameApp.Multiplayer;

/// <summary>
/// Owns multiplayer map interaction, selection, camera, and building-placement state.
/// </summary>
internal sealed partial class MultiplayerGameController
{
    private const float MouseWheelDeltaPerStep = 120f;

    /// <summary>
    /// The longest pause between two clicks on the same entity that still counts as one
    /// double click.
    /// </summary>
    private static readonly TimeSpan DoubleClickInterval = TimeSpan.FromMilliseconds(400);

    private readonly GameMapCamera _camera = new();
    private readonly HashSet<Guid> _selectedEntityIds = [];

    /// <summary>Exposes the current selection to the local hint renderer.</summary>
    internal IReadOnlySet<Guid> SelectedIds => _selectedEntityIds;
    private readonly HashSet<Guid> _routePathUnitIds = [];
    private readonly UnitControlGroups _controlGroups = new();
    private GameEntity[] _visibleEntities = [];
    private LockstepGameState? _visibleEntityState;
    private FogOfWarState? _visibleFogState;
    private int _visibleEntityTick = -1;
    private int _visibleEntityPlayerId;
    private bool _isShiftDown;
    private bool _isControlDown;
    private bool _isAltDown;
    private Guid _lastClickedEntityId;
    private uint _routePathId;
    private TimeSpan _lastClickTime = TimeSpan.MinValue;
    private MultiplayerSession? _session;
    private RenderableLevel? _map;
    private MultiplayerGameRenderer? _renderer;
    private bool _isMapDragging;
    private bool _hasMapDragMoved;
    private bool _isMapDragSuppressedUntilRightRelease;
    private bool _isMinimapDragging;
    private MinimapSize _minimapSize;
    private Point _mapDragAnchor;
    private int? _pendingBuildingDefinitionId;
    private Guid? _pendingBuildingProducerId;
    private Guid? _hoveredEntityId;
    private Guid? _hoveredOilPatchId;
    private bool _isEntitySelectionActive;
    private Point _entitySelectionAnchor;
    private Point _entitySelectionCurrent;
    private bool _isMoveTargetCursorVisible;
    private Guid? _hoveredHeadquartersDeploymentId;
    private Guid? _hoveredRecycleStructureId;
    private BuildingUpgradeTarget? _hoveredBuildingUpgrade;
    private UnitActionTarget? _hoveredUnitAction;
    private UnitActionTarget? _preparedUnitAction;
    private TargetSelectionFeedback? _targetSelectionFeedback;
    private UnitVoiceRequest? _pendingUnitVoice;

    /// <summary>Gets the camera used to render the active multiplayer map.</summary>
    internal GameMapCamera Camera => _camera;

    /// <summary>
    /// Gets the world area the map viewport currently shows.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="visibleWorldArea">Receives the visible world rectangle.</param>
    /// <returns>Whether a map is attached and the area could be determined.</returns>
    internal bool TryGetVisibleWorldArea(
        UiMetrics metrics,
        out Rectangle visibleWorldArea)
    {
        if (_map is null)
        {
            visibleWorldArea = Rectangle.Empty;
            return false;
        }

        visibleWorldArea = _camera.GetVisibleWorldArea(
            GameSidebarRenderer.GetMapViewportSize(metrics),
            MultiplayerMapRules.GetVisibleWorldBounds(_map.Level));
        return visibleWorldArea.Width > 0 && visibleWorldArea.Height > 0;
    }

    /// <summary>Gets whether a right-button map drag is active.</summary>
    internal bool IsMapDragging => _isMapDragging;

    /// <summary>Gets the fixed cursor anchor used while viewport dragging.</summary>
    internal Point MapDragAnchor => _mapDragAnchor;

    /// <summary>Gets the custom cursor selected by the current interaction state.</summary>
    internal GameCursorMode CursorMode
    {
        get
        {
            if (_isMapDragging)
            {
                return GameCursorMode.MapDrag;
            }

            if (_renderer?.IsRecycleModeActive == true)
            {
                return _hoveredRecycleStructureId is not null
                    ? GameCursorMode.RecycleBuilding
                    : GameCursorMode.RecycleBuildingUnavailable;
            }

            if (_hoveredBuildingUpgrade is BuildingUpgradeTarget upgrade)
            {
                return upgrade.Mode switch
                {
                    BuildingUpgradeTargetMode.Available => GameCursorMode.UpgradeBuilding,
                    BuildingUpgradeTargetMode.Cancel => GameCursorMode.CancelBuildingUpgrade,
                    _ => GameCursorMode.UpgradeBuildingUnavailable,
                };
            }

            return _hoveredHeadquartersDeploymentId is not null
                ? GameCursorMode.HeadquartersDeployment
                : _hoveredUnitAction is not null
                    ? _hoveredUnitAction.Kind switch
                    {
                        UnitActionKind.AssignTankerTarget or
                        UnitActionKind.DeployOilExtractor => GameCursorMode.TankerTarget,
                        UnitActionKind.RepairBuilding or
                        UnitActionKind.RepairVehicle or
                        UnitActionKind.RepairUnit => GameCursorMode.RepairTarget,
                        _ => GameCursorMode.ActionTarget,
                    }
                    : _hoveredEntityId is not null
                        ? GameCursorMode.EntitySelection
                        : _isMoveTargetCursorVisible
                            ? GameCursorMode.MoveTarget
                            : GameCursorMode.Default;
        }
    }

    /// <summary>Gets the most recently prepared action awaiting future command submission.</summary>
    internal UnitActionTarget? PreparedUnitAction => _preparedUnitAction;

    /// <summary>Gets the most recently issued target's presentation feedback.</summary>
    internal TargetSelectionFeedback? TargetSelectionFeedback => _targetSelectionFeedback;

    /// <summary>
    /// Takes the spoken response owed to the player, if any is pending.
    /// </summary>
    /// <returns>The pending response, which is cleared by this call.</returns>
    internal UnitVoiceRequest? TakePendingUnitVoice()
    {
        UnitVoiceRequest? pending = _pendingUnitVoice;
        _pendingUnitVoice = null;
        return pending;
    }

    /// <summary>Gets whether the operating-system mouse pointer should be visible.</summary>
    internal bool IsMouseVisible => CursorMode == GameCursorMode.Default;

    /// <summary>
    /// Starts interaction with an attached multiplayer match and centers its camera.
    /// </summary>
    /// <param name="session">The active multiplayer session.</param>
    /// <param name="map">The selected renderable map.</param>
    /// <param name="renderer">The gameplay renderer receiving sidebar selection state.</param>
    /// <param name="startPosition">The local player's assigned world start position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Enter(
        MultiplayerSession session,
        RenderableLevel map,
        MultiplayerGameRenderer renderer,
        StartPosition startPosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(renderer);
        Reset();
        _session = session;
        _map = map;
        _renderer = renderer;
        _camera.Reset(metrics.Scale);
        _camera.CenterOn(
            new Vector2(startPosition.PosX, startPosition.PosY),
            MultiplayerMapRules.GetVisibleWorldBounds(map.Level),
            GameSidebarRenderer.GetMapViewportSize(metrics));
    }

    /// <summary>
    /// Updates selection, camera input, and pointer hover for one frame.
    /// </summary>
    /// <param name="mouseState">The current mouse state.</param>
    /// <param name="previousMouseState">The previous frame's mouse state.</param>
    /// <param name="isActive">Whether the game window and multiplayer screen are active.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="mapDragMode">The configured right-drag behavior.</param>
    /// <param name="minimapSize">The configured minimap size.</param>
    /// <param name="animationElapsedTime">The elapsed presentation time.</param>
    internal void Update(
        MouseState mouseState,
        MouseState previousMouseState,
        KeyboardEdge keyboard,
        bool isActive,
        UiMetrics metrics,
        MapDragMode mapDragMode,
        MinimapSize minimapSize,
        TimeSpan animationElapsedTime)
    {
        // The click handlers of the screen are driven by the application input dispatch and
        // never see the keyboard, so the modifiers they need are picked up here.
        _isShiftDown = keyboard.IsShiftDown;
        _isControlDown = keyboard.IsControlDown;
        _isAltDown = keyboard.IsAltDown;
        _minimapSize = minimapSize;
        UpdateEntitySelection(
            mouseState,
            keyboard,
            isActive,
            metrics,
            animationElapsedTime);
        ProcessMapInput(
            mouseState,
            previousMouseState,
            isActive,
            metrics,
            mapDragMode);
        UpdateEntityHover(
            mouseState.Position,
            keyboard.IsAltDown,
            isActive,
            metrics);
        RemoveLostControlGroupMembers();
    }

    /// <summary>
    /// Orders every selected loaded transporter to put its passengers back on the map.
    /// </summary>
    /// <returns>Whether at least one selected transporter had somebody to let out.</returns>
    internal bool UnloadSelectedTransports()
    {
        if (_session?.State is not LockstepGameState state)
        {
            return false;
        }

        Guid[] transporters = state.Map.Entities
            .OfType<MobileEntity>()
            .Where(unit =>
                _selectedEntityIds.Contains(unit.Id) &&
                unit.OwnerId == _session.LocalPlayerId &&
                !unit.IsDestroyed &&
                TransportSystem.GetPassengers(state.Map, unit).Count > 0)
            .OrderBy(unit => unit.Id)
            .Select(unit => unit.Id)
            .ToArray();
        if (transporters.Length == 0)
        {
            return false;
        }

        _session.Commands?.SubmitUnloadTransport(transporters);
        RequestUnitVoice(UnitVoiceKind.Ordered);
        return true;
    }

    /// <summary>
    /// Stores the selected owned units as the numbered group.
    /// </summary>
    /// <param name="group">The group number from zero through nine.</param>
    /// <remarks>
    /// Only living units of the player belong in a group: a building cannot be commanded as
    /// part of one, and neither can anything that belongs to somebody else.
    /// </remarks>
    internal void AssignControlGroup(int group)
    {
        if (_session?.State is not LockstepGameState state)
        {
            return;
        }

        _controlGroups.Assign(
            group,
            state.Map.Entities
                .OfType<MobileEntity>()
                .Where(unit =>
                    unit.OwnerId == _session.LocalPlayerId &&
                    !unit.IsDestroyed &&
                    _selectedEntityIds.Contains(unit.Id))
                .Select(unit => unit.Id));
    }

    /// <summary>
    /// Selects the members of the numbered group.
    /// </summary>
    /// <param name="group">The group number from zero through nine.</param>
    /// <remarks>
    /// A group that holds nothing leaves the selection alone. Emptying it on a mistyped digit
    /// would cost the player the units they had picked for the order they were about to give.
    /// </remarks>
    internal void SelectControlGroup(int group)
    {
        IReadOnlyList<Guid> members = _controlGroups.Get(group);
        if (members.Count == 0)
        {
            return;
        }

        _selectedEntityIds.Clear();
        foreach (Guid unitId in members)
        {
            _selectedEntityIds.Add(unitId);
        }

        _preparedUnitAction = null;
        RequestUnitVoice(UnitVoiceKind.Selected);
    }

    /// <summary>
    /// Selects the living research building of the local player.
    /// </summary>
    /// <remarks>
    /// The three research-building definitions are faction-specific counterparts of the same
    /// building. If the research building is unavailable, the current selection is preserved.
    /// </remarks>
    internal void SelectResearchBuilding()
    {
        if (_session?.State is not LockstepGameState state)
        {
            return;
        }

        Building? researchBuilding = FindResearchBuilding(
            state.Map.Entities,
            _session.LocalPlayerId);
        if (researchBuilding is null)
        {
            return;
        }

        _selectedEntityIds.Clear();
        _selectedEntityIds.Add(researchBuilding.Id);
        _preparedUnitAction = null;
    }

    /// <summary>
    /// Finds the living research building owned by a player.
    /// </summary>
    /// <param name="entities">The entities to search.</param>
    /// <param name="ownerId">The player whose research building is requested.</param>
    /// <returns>The research building, or <see langword="null"/> when none exists.</returns>
    internal static Building? FindResearchBuilding(IEnumerable<GameEntity> entities, int ownerId)
    {
        ArgumentNullException.ThrowIfNull(entities);

        return entities
            .OfType<Building>()
            .Where(building =>
                building.OwnerId == ownerId &&
                !building.IsDestroyed &&
                UpgradeEffectResolver.IsResearchBuilding(building.DefinitionId))
            .OrderBy(building => building.Id)
            .FirstOrDefault();
    }

    /// <summary>
    /// Drops the units of every group that no longer live on the map.
    /// </summary>
    private void RemoveLostControlGroupMembers()
    {
        if (_session?.State is not LockstepGameState state)
        {
            return;
        }

        _controlGroups.RemoveMissing(state.Map.Entities
            .OfType<MobileEntity>()
            .Where(unit => !unit.IsDestroyed)
            .Select(unit => unit.Id)
            .ToHashSet());
    }

    /// <summary>
    /// Handles a left-button press for sidebar actions, placement, or entity selection.
    /// </summary>
    /// <param name="mousePosition">The pressed screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>How the click was answered by the sidebar or the map.</returns>
    internal MatchInputOutcome ProcessLeftPress(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (_renderer is null || _session?.State is null || _map is null)
        {
            return MatchInputOutcome.Ignored;
        }

        // Sidebar overlays get first refusal, including rejected clicks and clicks outside the map.
        if (ProcessSidebarLeftPress(mousePosition, metrics) is MatchInputOutcome sidebarOutcome)
        {
            return sidebarOutcome;
        }

        if (!GameSidebarRenderer.GetMapViewportBounds(metrics).Contains(mousePosition))
        {
            return MatchInputOutcome.Ignored;
        }

        // The minimap covers the map viewport and must consume the press before map actions.
        if (IsMinimapPress(mousePosition, metrics))
        {
            return MatchInputOutcome.Accepted;
        }

        if (_renderer?.UnloadButton.Contains(mousePosition) == true)
        {
            return UnloadSelectedTransports() ? MatchInputOutcome.Accepted : MatchInputOutcome.Rejected;
        }

        if (TryProcessSpecialActionLeftPress(GetWorldPosition(mousePosition, metrics)))
        {
            // Ignored suppresses UI feedback; it does not mean this press may fall through.
            return MatchInputOutcome.Ignored;
        }

        return ProcessPlacementOrSelectionLeftPress(mousePosition, metrics);
    }

    /// <summary>Handles sidebar actions before map input, retaining their feedback and placement cancellation.</summary>
    /// <returns>The consumed click's feedback, or null when the map may handle the press.</returns>
    private MatchInputOutcome? ProcessSidebarLeftPress(Point mousePosition, UiMetrics metrics)
    {
        if (_renderer is null || _session?.State is null)
        {
            return null;
        }

        if (_isAltDown && TryCenterOnProducer(mousePosition, metrics))
        {
            return MatchInputOutcome.Accepted;
        }

        bool recycleModeWasActive = _renderer.IsRecycleModeActive;
        bool sidebarConsumed = _renderer.ProcessSidebarClick(
            metrics,
            mousePosition,
            out GameSidebarProductSelection? selection,
            out GameSidebarPrototypeAction? prototypeAction,
            out GameSidebarAllianceEntry? allianceChange,
            out bool sidebarRejected);
        if (!recycleModeWasActive && _renderer.IsRecycleModeActive)
        {
            CancelBuildingPlacement();
        }
        if (sidebarRejected)
        {
            return MatchInputOutcome.Rejected;
        }
        if (allianceChange is GameSidebarAllianceEntry changedAlliance)
        {
            if (changedAlliance.HasDeclared)
            {
                _session.Commands?.SubmitAllianceEnd(changedAlliance.PlayerId);
            }
            else
            {
                _session.Commands?.SubmitAllianceDeclaration(changedAlliance.PlayerId);
            }

            return MatchInputOutcome.Accepted;
        }

        if (prototypeAction is GameSidebarPrototypeAction requestedPrototypeAction)
        {
            CancelBuildingPlacement();
            SubmitPrototypeAction(requestedPrototypeAction);
            return MatchInputOutcome.Accepted;
        }

        if (selection is GameSidebarProductSelection selectedProduct &&
            _session.State.Production.Players.TryGetValue(
                _session.LocalPlayerId,
                out PlayerProductionState? player))
        {
            CancelBuildingPlacement();
            ProductionDefinition product = selectedProduct.Definition;
            if (ResolveProducerId(player, selectedProduct) is not Guid selectedProducerId)
            {
                return MatchInputOutcome.Rejected;
            }

            if (product.RequiresPlacement)
            {
                _pendingBuildingDefinitionId = product.DefinitionId;
                _pendingBuildingProducerId = selectedProducerId;
                _renderer.SetSelectedPlacement(product.DefinitionId);
            }
            else if (_isControlDown)
            {
                _session.Commands?.SubmitContinuousProduct(selectedProducerId, product.DefinitionId);
            }
            else
            {
                _session.Commands?.SubmitProduct(selectedProducerId, product.DefinitionId);
            }

            return MatchInputOutcome.Accepted;
        }

        return sidebarConsumed ? MatchInputOutcome.Accepted : null;
    }

    /// <summary>
    /// Presses one fixed sidebar button through its hotkey.
    /// </summary>
    /// <param name="row">The row of the pressed button.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>How the sidebar answered the press, exactly as it answers a click.</returns>
    internal MatchInputOutcome PressSidebarButton(int row, UiMetrics metrics) =>
        ProcessSidebarLeftPress(GameSidebarLayout.GetMainTileBounds(metrics, row).Center, metrics)
            ?? MatchInputOutcome.Ignored;

    /// <summary>
    /// Centers the view on the building that makes the product on the clicked sidebar tile.
    /// </summary>
    /// <param name="mousePosition">The pressed screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>Whether a product tile with a producer was hit, which then orders nothing.</returns>
    private bool TryCenterOnProducer(Point mousePosition, UiMetrics metrics)
    {
        if (_map is null ||
            _session?.State is not LockstepGameState state ||
            _renderer?.TryGetSidebarProducerAt(metrics, mousePosition, out Guid producerId) != true ||
            !state.Map.TryGetEntity(producerId, out GameEntity? producer))
        {
            return false;
        }

        _camera.CenterOn(
            producer.Position.ToVector2(),
            MultiplayerMapRules.GetVisibleWorldBounds(_map.Level),
            GameSidebarRenderer.GetMapViewportSize(metrics));
        return true;
    }

    /// <summary>Processes recycling, upgrades, and headquarters deployment in that order.</summary>
    /// <returns>Whether a special action consumed the press, even when it issues no command or UI feedback.</returns>
    private bool TryProcessSpecialActionLeftPress(Point worldPosition)
    {
        if (_renderer is null || _session?.State is null)
        {
            return false;
        }

        if (_renderer.IsRecycleModeActive)
        {
            StructureEntity? recycleTarget = BuildingRecycleTargetResolver.Resolve(
                _session.State.Map,
                _session.LocalPlayerId,
                worldPosition);
            if (recycleTarget is not null)
            {
                _session.Commands?.SubmitBuildingRecycling(recycleTarget.Id);
            }

            return true;
        }

        BuildingUpgradeTarget? upgradeTarget = ResolveBuildingUpgradeTarget(worldPosition);
        if (upgradeTarget is not null)
        {
            if (upgradeTarget.Mode == BuildingUpgradeTargetMode.Available)
            {
                _session.Commands?.SubmitBuildingUpgrade(
                    upgradeTarget.ResearchBuildingId,
                    upgradeTarget.TargetBuildingId);
            }
            else if (upgradeTarget is
            {
                Mode: BuildingUpgradeTargetMode.Cancel,
                OrderId: Guid orderId,
            })
            {
                _session.Commands?.SubmitBuildingUpgradePause(orderId);
            }

            return true;
        }

        Vehicle? deployableHeadquarters = HeadquartersDeploymentTargetResolver.Resolve(
            _session.State.Map,
            _session.LocalPlayerId,
            worldPosition,
            _selectedEntityIds);
        // Shift builds a selection, so shift-clicking a selected headquarters takes it out of
        // the selection instead of putting it down for good.
        if (_pendingBuildingDefinitionId is null &&
            !_isShiftDown &&
            deployableHeadquarters is not null)
        {
            _session.Commands?.SubmitHeadquartersDeployment(deployableHeadquarters.Id);
            return true;
        }

        return false;
    }

    /// <summary>Starts selection or attempts placement, retaining placement mode after a refused position.</summary>
    private MatchInputOutcome ProcessPlacementOrSelectionLeftPress(Point mousePosition, UiMetrics metrics)
    {
        if (_session?.State is null)
        {
            return MatchInputOutcome.Ignored;
        }

        if (_pendingBuildingDefinitionId is not int buildingDefinitionId ||
            _pendingBuildingProducerId is not Guid producerId)
        {
            BeginEntitySelection(mousePosition, metrics);
            return MatchInputOutcome.Ignored;
        }

        FixedVector2 placementPosition = GetSnappedWorldPosition(
            mousePosition,
            buildingDefinitionId,
            metrics);
        if (!new BuildingSystem(_session.State.Map).CanPlace(
                buildingDefinitionId,
                placementPosition,
                _session.LocalPlayerId))
        {
            // Play rejection feedback for a blocked placement.
            return MatchInputOutcome.Rejected;
        }

        _session.Commands?.SubmitProduct(producerId, buildingDefinitionId, placementPosition);
        CancelBuildingPlacement();
        return MatchInputOutcome.Ignored;
    }

    /// <summary>
    /// Creates the current cursor preview when a building is selected and the cursor is over the map.
    /// </summary>
    /// <param name="mousePosition">The current mouse position in screen pixels.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The current preview, or <see langword="null"/> outside placement mode.</returns>
    internal BuildingPlacementPreview? GetBuildingPlacementPreview(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (_pendingBuildingDefinitionId is not int definitionId ||
            _session?.State is null ||
            _map is null ||
            !GameSidebarRenderer.GetMapViewportBounds(metrics).Contains(mousePosition))
        {
            return null;
        }

        FixedVector2 position = GetSnappedWorldPosition(
            mousePosition,
            definitionId,
            metrics);
        BuildingPlacementEvaluation placement = new BuildingSystem(
            _session.State.Map).EvaluatePlacement(
            definitionId,
            position,
            _session.LocalPlayerId);
        return new BuildingPlacementPreview(
            definitionId,
            _session.LocalPlayerId,
            position,
            placement);
    }

    /// <summary>
    /// Handles a right-button press anywhere in the game window.
    /// </summary>
    /// <param name="mousePosition">The pressed screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void ProcessRightPress(Point mousePosition, UiMetrics metrics)
    {
        if (ProcessSidebarRightPress(mousePosition, metrics))
        {
            _isMapDragSuppressedUntilRightRelease = true;
            return;
        }

        if (_pendingBuildingDefinitionId is not null)
        {
            CancelBuildingPlacement();
            _isMapDragSuppressedUntilRightRelease = true;
        }

        _renderer?.DeactivateRecycleMode();
    }

    /// <summary>
    /// Decreases the production queue counter of a right-clicked sidebar unit product.
    /// </summary>
    /// <param name="mousePosition">The pressed screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>Whether the open build submenu consumed the press.</returns>
    private bool ProcessSidebarRightPress(
        Point mousePosition,
        UiMetrics metrics)
    {
        if (_renderer is null || _session?.State is null)
        {
            return false;
        }

        if (!_renderer.ProcessSidebarRightClick(
                metrics,
                mousePosition,
                out GameSidebarProductSelection? selection,
                out GameSidebarPrototypeAction? prototypeAction))
        {
            return false;
        }

        if (prototypeAction is GameSidebarPrototypeAction requestedPrototypeAction)
        {
            SubmitPrototypeAction(requestedPrototypeAction);
            return true;
        }

        if (selection is not GameSidebarProductSelection selectedProduct ||
            !_session.State.Production.Players.TryGetValue(
                _session.LocalPlayerId,
                out PlayerProductionState? player))
        {
            return false;
        }

        if (ResolveProducerId(player, selectedProduct) is not Guid producerId)
        {
            return true;
        }

        int definitionId = selectedProduct.Definition.DefinitionId;
        if (!_isControlDown)
        {
            _session.Commands?.SubmitProductQuantityDecrease(producerId, definitionId);
        }
        else if (_session.State.Production.FindProductOrderId(
                _session.LocalPlayerId,
                producerId,
                definitionId) is Guid orderId)
        {
            _session.Commands?.SubmitProductionCancel(orderId);
        }

        return true;
    }

    /// <summary>
    /// Submits one action requested by the prototype configurator.
    /// </summary>
    /// <param name="action">The prototype action produced by a sidebar click.</param>
    private void SubmitPrototypeAction(GameSidebarPrototypeAction action)
    {
        if (_session?.Commands is not MatchCommands commands)
        {
            return;
        }

        switch (action.Kind)
        {
            case GameSidebarPrototypeActionKind.SaveDesign:
                commands.SubmitPrototypeDesign(
                    action.FactoryId,
                    action.DesignSlot,
                    action.ConfigurationWord);
                break;
            case GameSidebarPrototypeActionKind.StartProduct:
                if (_isControlDown)
                {
                    commands.SubmitContinuousPrototypeProduct(action.FactoryId, action.DesignSlot);
                }
                else
                {
                    commands.SubmitPrototypeProduct(action.FactoryId, action.DesignSlot);
                }

                break;
            case GameSidebarPrototypeActionKind.DecreaseQuantity:
                if (!_isControlDown)
                {
                    commands.SubmitPrototypeQuantityDecrease(action.FactoryId, action.DesignSlot);
                }
                else if (_session?.State?.Production.FindPrototypeOrderId(
                        _session.LocalPlayerId,
                        action.FactoryId,
                        action.DesignSlot) is Guid orderId)
                {
                    commands.SubmitProductionCancel(orderId);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }
    }

    /// <summary>
    /// Resolves the building that executes one sidebar selection.
    /// </summary>
    /// <param name="player">The local player's production state.</param>
    /// <param name="selection">The clicked product and its optional producer column.</param>
    /// <returns>
    /// The clicked column's building, the default producer for categories without columns,
    /// or <see langword="null"/> when no producer is available.
    /// </returns>
    private Guid? ResolveProducerId(
        PlayerProductionState player,
        GameSidebarProductSelection selection)
    {
        if (selection.ProducerId is Guid producerId)
        {
            return producerId;
        }

        return _session?.State is null
            ? null
            : new ProductionAvailabilityService(_session.State.Map)
                .FindDefaultProducer(player, selection.Definition)?.Id;
    }

    /// <summary>
    /// Gets the visible drag-selection rectangle in screen coordinates.
    /// </summary>
    /// <returns>The rectangle after the drag threshold is crossed; otherwise <see langword="null"/>.</returns>
    internal Rectangle? GetEntitySelectionRectangle() =>
        _isEntitySelectionActive && EntitySelectionRectangle.IsDrag(
            _entitySelectionAnchor,
            _entitySelectionCurrent)
            ? EntitySelectionRectangle.CreateInclusiveBounds(
                _entitySelectionAnchor,
                _entitySelectionCurrent)
            : null;

    /// <summary>
    /// Gets the current selected entity statuses for map overlays.
    /// </summary>
    /// <returns>The presentation states of all selected entities still on the map.</returns>
    internal IReadOnlyList<EntitySelectionStatus> GetSelectedEntityStatuses()
    {
        if (_session?.State is null)
        {
            return [];
        }

        IReadOnlyDictionary<Guid, int> producerNumbers =
            GetProducerColumnNumbers(_session.State);
        IReadOnlyList<GameEntity> visible = GetVisibleEntities();
        bool inspectHealth = _hoveredEntityId.HasValue && visible.Any(entity =>
            entity is MobileEntity unit && unit.OwnerId == _session.LocalPlayerId &&
            _selectedEntityIds.Contains(unit.Id) && PrototypeRepairSystem.IsRepairer(unit));

        return visible
            .Where(entity =>
                _selectedEntityIds.Contains(entity.Id) ||
                entity.Id == _hoveredOilPatchId ||
                inspectHealth && entity is MobileEntity && entity.Id == _hoveredEntityId &&
                entity.OwnerId == _session.LocalPlayerId)
            .Select(entity => EntitySelectionStatusResolver.Resolve(
                entity,
                _session.State.Production.Players,
                producerNumbers.TryGetValue(entity.Id, out int producerNumber)
                    ? producerNumber
                    : null,
                _controlGroups.FindGroup(entity.Id),
                _session.State.Map))
            .ToArray();
    }

    /// <summary>
    /// Gets the entities the local player may interact with, cached for one simulation tick.
    /// </summary>
    /// <returns>The complete entity list without fog, or a filtered snapshot with fog.</returns>
    private IReadOnlyList<GameEntity> GetVisibleEntities()
    {
        if (_session?.State is not LockstepGameState state)
        {
            return [];
        }

        if (state.FogOfWar.Mode == MultiplayerFogOfWarMode.Off)
        {
            return state.Map.Entities;
        }

        int playerId = _session.LocalPlayerId;
        if (ReferenceEquals(_visibleEntityState, state) &&
            ReferenceEquals(_visibleFogState, state.FogOfWar) &&
            _visibleEntityTick == state.CurrentTick &&
            _visibleEntityPlayerId == playerId)
        {
            return _visibleEntities;
        }

        _visibleEntities = state.Map.Entities
            .Where(entity => state.FogOfWar.IsEntityVisible(playerId, entity, state.Match))
            .ToArray();
        _visibleEntityState = state;
        _visibleFogState = state.FogOfWar;
        _visibleEntityTick = state.CurrentTick;
        _visibleEntityPlayerId = playerId;
        return _visibleEntities;
    }

    /// <summary>
    /// Gets the sidebar column number of every local unit-production building.
    /// </summary>
    /// <param name="state">The deterministic state containing the buildings.</param>
    /// <returns>The one-based column numbers keyed by building identifier.</returns>
    private IReadOnlyDictionary<Guid, int> GetProducerColumnNumbers(LockstepGameState state)
    {
        if (_session is null ||
            !state.Production.Players.TryGetValue(
                _session.LocalPlayerId,
                out PlayerProductionState? player))
        {
            return new Dictionary<Guid, int>();
        }

        var availabilityService = new ProductionAvailabilityService(state.Map);
        var columnNumbers = new Dictionary<Guid, int>();
        foreach (int producerDefinitionId in state.Map.Entities
            .OfType<Building>()
            .Where(building =>
                building.OwnerId == _session.LocalPlayerId &&
                ProductionDefinitionCatalog.IsUnitProducerBuilding(building.DefinitionId))
            .Select(building => building.DefinitionId)
            .Distinct())
        {
            IReadOnlyList<Building> producers = availabilityService.GetProducers(
                player,
                producerDefinitionId);
            for (int columnIndex = 0; columnIndex < producers.Count; columnIndex++)
            {
                columnNumbers[producers[columnIndex].Id] = columnIndex + 1;
            }
        }

        return columnNumbers;
    }

    /// <summary>
    /// Stops selected units, cancels manual tower attacks and clears producer rally points.
    /// </summary>
    internal void StopSelection()
    {
        if (_session?.State is not LockstepGameState state)
        {
            return;
        }

        Guid[] unitIds = _selectedEntityIds
            .Where(id => state.CanStopUnit(_session.LocalPlayerId, id))
            .ToArray();

        _session.Commands?.SubmitMovementStops(unitIds);
        ClearSelectedProducerRallyPoints();
    }

    /// <summary>
    /// Clears the gathering point of every selected owned producing building.
    /// </summary>
    internal void ClearSelectedProducerRallyPoints()
    {
        if (_session?.State is not LockstepGameState state)
        {
            return;
        }

        foreach (Building producer in state.Map.Entities
            .OfType<Building>()
            .Where(building =>
                building.OwnerId == _session.LocalPlayerId &&
                building.RallyPoint is not null &&
                building.ProducesMobileUnits &&
                _selectedEntityIds.Contains(building.Id))
            .OrderBy(building => building.Id)
            .ToArray())
        {
            _session.Commands?.SubmitProducerRallyPoint(producer.Id, FixedVector2.Zero, isSet: false);
        }
    }

    /// <summary>
    /// Detaches the current match and clears all transient interaction state.
    /// </summary>
    internal void Reset()
    {
        EndMapDrag();
        _isMapDragSuppressedUntilRightRelease = false;
        _renderer?.DeactivateRecycleMode();
        CancelBuildingPlacement();
        _session = null;
        _map = null;
        _renderer = null;
        _hoveredEntityId = null;
        _hoveredOilPatchId = null;
        _hoveredHeadquartersDeploymentId = null;
        _hoveredRecycleStructureId = null;
        _hoveredBuildingUpgrade = null;
        _isMoveTargetCursorVisible = false;
        _hoveredUnitAction = null;
        _preparedUnitAction = null;
        _targetSelectionFeedback = null;
        _isShiftDown = false;
        _isControlDown = false;
        _isAltDown = false;
        _selectedEntityIds.Clear();
        _controlGroups.Clear();
        _visibleEntities = [];
        _visibleEntityState = null;
        _visibleFogState = null;
        _visibleEntityTick = -1;
        _visibleEntityPlayerId = 0;
        CancelEntitySelection();
        _camera.Reset();
    }
}
