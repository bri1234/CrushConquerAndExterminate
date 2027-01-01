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
using GameApp.Sidebar;
using GameApp.UI;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Render;
using GameCoreLib.Production;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Draws the selected multiplayer map, deterministic game state, and synchronization diagnostics.
/// </summary>
internal sealed partial class MultiplayerGameRenderer : IDisposable
{
    private const int SelectionDashLength = 6;
    private const int SelectionDashGap = 4;
    private const int SelectionLineThickness = 1;

    /// <summary>The length of one dash of a gathering-point line, in world pixels.</summary>
    private const float RallyDashLength = 5f;

    /// <summary>The gap between two dashes of a gathering-point line, in world pixels.</summary>
    private const float RallyDashGap = 4f;

    /// <summary>How fast the dashes travel along the line, in world pixels per second.</summary>
    private const float RallyDashSpeed = 18f;

    /// <summary>The arm length of the cross marking a gathering point, in world pixels.</summary>
    private const float RallyCrossRadius = 5f;

    /// <summary>The stroke width of the cross marking a gathering point, in world pixels.</summary>
    private const float RallyCrossThickness = 3f;

    /// <summary>The colour of a gathering-point line and its cross.</summary>
    private static readonly Color RallyPointColor = new(130, 230, 145);
    private static readonly Color CollisionOverlayColor = new(164, 72, 224, 96);
    private readonly GraphicsDevice _graphicsDevice;
    private readonly Texture2D _pixel;
    private readonly GameSidebarRenderer _sidebarRenderer;
    private readonly FogOfWarRenderer _fogOfWarRenderer;
    private readonly MinimapRenderer _minimapRenderer;
    private readonly TerrainRenderer _terrain;
    private readonly RasterizerState _mapRasterizerState;
    private readonly GameSettings _settings;
    private readonly WorldRenderTarget _world = new();

    private readonly SpriteFont _resourceFont;
    private readonly HashSet<Guid> _visibleEntityIds = [];
    private LockstepGameState? _visibleEntityState;
    private FogOfWarState? _visibleFogState;
    private int _visibleEntityTick = -1;
    private int _visibleEntityPlayerId;
    private readonly GameCursorRenderer _cursorRenderer;
    private readonly BuildingRepairOverlay _repairOverlay = new();

    /// <summary>
    /// Creates the multiplayer game graphics.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    /// <param name="content">The content manager used to load the resource-counter font.</param>
    /// <param name="settings">Applied player preferences, including graphics quality.</param>
    internal MultiplayerGameRenderer(GraphicsDevice graphicsDevice, ContentManager content, GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(content);
        _settings = settings;
        _graphicsDevice = graphicsDevice;
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _sidebarRenderer = new GameSidebarRenderer(content);
        _cursorRenderer = new GameCursorRenderer(content.Load<Texture2D>("MapCursors"));
        _fogOfWarRenderer = new FogOfWarRenderer(graphicsDevice);
        _minimapRenderer = new MinimapRenderer(graphicsDevice);
        _terrain = new TerrainRenderer(graphicsDevice);
        _mapRasterizerState = new RasterizerState { ScissorTestEnable = true };
        _resourceFont = content.Load<SpriteFont>("ResourceFont");
    }

    /// <summary>Selects the local player's command atlas.</summary>
    internal void SetSidebarFaction(GameSpriteFaction faction) => _sidebarRenderer.SetFaction(faction);

    /// <summary>
    /// Detaches cached resources that originate from the active game asset set.
    /// </summary>
    internal void InvalidateGameAssets()
    {
        _sidebarRenderer.ResetIcons();
    }

    /// <summary>
    /// Handles a click on the fixed sidebar or its currently open visual submenu.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <returns>Whether the sidebar consumed the click.</returns>
    internal bool ProcessSidebarClick(UiMetrics metrics, Point position) =>
        _sidebarRenderer.ProcessClick(metrics, position);

    /// <summary>
    /// Handles a sidebar click and returns a selected currently visible product.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="selection">Receives a selected regular product.</param>
    /// <param name="prototypeAction">Receives a requested prototype action.</param>
    /// <param name="allianceChange">Receives the player whose alliance tile was clicked.</param>
    /// <param name="wasRejected">
    /// Receives whether a locked button or a currently unavailable product was hit.
    /// </param>
    /// <returns>Whether the sidebar consumed the click.</returns>
    internal bool ProcessSidebarClick(
        UiMetrics metrics,
        Point position,
        out GameSidebarProductSelection? selection,
        out GameSidebarPrototypeAction? prototypeAction,
        out GameSidebarAllianceEntry? allianceChange,
        out bool wasRejected) =>
        _sidebarRenderer.ProcessClick(
            metrics,
            position,
            out selection,
            out prototypeAction,
            out allianceChange,
            out wasRejected);

    /// <summary>Gets whether the message line is open and receives the keyboard.</summary>
    internal bool IsMessageInputOpen => _sidebarRenderer.IsMessageInputOpen;

    /// <summary>Closes the message line.</summary>
    internal void CloseMessageInput() => _sidebarRenderer.CloseMessageInput();

    /// <summary>
    /// Handles a right-click and returns the queued unit product whose counter must decrease.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The clicked screen position.</param>
    /// <param name="selection">Receives the clicked product and its producer column.</param>
    /// <param name="prototypeAction">Receives a requested prototype queue decrease.</param>
    /// <returns>Whether the sidebar consumed the click.</returns>
    internal bool ProcessSidebarRightClick(
        UiMetrics metrics,
        Point position,
        out GameSidebarProductSelection? selection,
        out GameSidebarPrototypeAction? prototypeAction) =>
        _sidebarRenderer.ProcessRightClick(
            metrics,
            position,
            out selection,
            out prototypeAction);

    /// <summary>
    /// Finds the building that makes the product on the sidebar tile at a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The screen position to inspect.</param>
    /// <param name="producerId">Receives the building behind the product.</param>
    /// <returns>Whether a product tile with a producer lies at the position.</returns>
    internal bool TryGetSidebarProducerAt(UiMetrics metrics, Point position, out Guid producerId) =>
        _sidebarRenderer.TryGetProducerAt(metrics, position, out producerId);

    /// <summary>Gets whether the sidebar recycle command is active.</summary>
    internal bool IsRecycleModeActive => _sidebarRenderer.IsRecycleModeActive;

    /// <summary>Deactivates the sidebar recycle command.</summary>
    internal void DeactivateRecycleMode() => _sidebarRenderer.DeactivateRecycleMode();

    /// <summary>Gets whether the minimap is currently drawn.</summary>
    internal bool IsMinimapVisible => _sidebarRenderer.IsMinimapVisible;

    /// <summary>Shows or hides the minimap, ignoring the request while it is locked.</summary>
    internal void ToggleMinimap() => _sidebarRenderer.ToggleMinimap();

    /// <summary>
    /// Changes the building product highlighted as selected in the sidebar.
    /// </summary>
    /// <param name="definitionId">The selected building definition, or <see langword="null"/>.</param>
    internal void SetSelectedPlacement(int? definitionId) =>
        _sidebarRenderer.SetSelectedPlacement(definitionId);

    /// <summary>
    /// Advances the delayed hover popup of the currently open sidebar category.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The current pointer position.</param>
    /// <param name="elapsed">The non-negative elapsed interface time.</param>
    /// <param name="isEnabled">Whether the active match currently accepts hover input.</param>
    internal void UpdateSidebarHover(
        UiMetrics metrics,
        Point position,
        TimeSpan elapsed,
        bool isEnabled) =>
        _sidebarRenderer.UpdateHover(metrics, position, elapsed, isEnabled);

    /// <summary>
    /// Draws one match frame: the world, the interface above it, and the debug overlays.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="view">Everything this frame is composed from.</param>
    internal void Draw(SpriteBatch spriteBatch, SpriteFont font, MatchFrameView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(view.SelectedEntityStatuses);
        MatchFrameGeometry geometry = ResolveGeometry(view);
        int mapLevel = view.Session.State is { } minimapState &&
            geometry.LocalProductionPlayer is { } minimapPlayer
            ? MinimapCapability.GetMapLevel(minimapState.Map, minimapPlayer.PlayerId)
            : 0;
        _sidebarRenderer.SetMinimapAvailable(mapLevel > 0);
        _sidebarRenderer.SetCommandsAvailable(!view.Session.IsObserver);
        _sidebarRenderer.SetMessagesAvailable(view.Session.CanSendMessages);
        if (view.Session.State is { } allianceState)
        {
            _sidebarRenderer.SetAllianceEntries(GameSidebarAllianceView.Create(
                allianceState.Match,
                view.Session.LocalPlayerId,
                view.Session.LobbyPlayers));
        }

        if (_sidebarRenderer.IsMinimapVisible)
        {
            // Baking the terrain changes the render target, so it has to happen before the
            // first sprite batch of the frame is begun.
            _minimapRenderer.Prepare(spriteBatch, view.Map, view.Map.ResolveStyle(_settings.TerrainStyle), mapLevel);
        }

        UpdateControlHint(view);
        DrawWorld(spriteBatch, view, geometry);
        DrawInterface(spriteBatch, font, view, geometry);
        DrawResourceCounter(spriteBatch, view, geometry);
        DrawCollisionOverlayPass(spriteBatch, view, geometry);
    }

    /// <summary>
    /// The values every pass of one frame needs, resolved once at its start.
    /// </summary>
    /// <param name="VisibleWorldArea">The world rectangle the map viewport shows.</param>
    /// <param name="VisibleEntityIds">The entities fog of war permits, or null without fog.</param>
    /// <param name="LocalProductionPlayer">The local player's production state, if it exists.</param>
    private readonly record struct MatchFrameGeometry(
        Rectangle VisibleWorldArea,
        IReadOnlySet<Guid>? VisibleEntityIds,
        PlayerProductionState? LocalProductionPlayer);

    /// <summary>
    /// Resolves what the passes of one frame share.
    /// </summary>
    /// <param name="view">The frame being drawn.</param>
    /// <returns>The shared geometry and player state.</returns>
    /// <remarks>
    /// This is an instance method because the visible-entity set is cached for one simulation
    /// tick on the renderer; resolving it here is what keeps the passes below from each
    /// repeating the same fog query.
    /// </remarks>
    private MatchFrameGeometry ResolveGeometry(MatchFrameView view)
    {
        PlayerProductionState? localProductionPlayer = null;
        view.Session.State?.Production.Players.TryGetValue(
            view.Session.LocalPlayerId,
            out localProductionPlayer);
        Rectangle visibleWorldArea = view.Camera.GetVisibleWorldArea(
            GameSidebarRenderer.GetMapViewportSize(view.Metrics),
            MultiplayerMapRules.GetVisibleWorldBounds(view.Map.Level));
        IReadOnlySet<Guid>? visibleEntityIds = view.Session.State is LockstepGameState state
            ? GetVisibleEntityIds(state, view.Session.LocalPlayerId)
            : null;
        return new MatchFrameGeometry(visibleWorldArea, visibleEntityIds, localProductionPlayer);
    }

    /// <summary>
    /// Draws the map and everything that lives in world coordinates on it.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="view">The frame being drawn.</param>
    /// <param name="geometry">The shared geometry of this frame.</param>
    /// <remarks>
    /// This pass is scissored to the map viewport and scaled by the camera zoom, so the sidebar
    /// keeps its own size while the world grows and shrinks under it.
    /// </remarks>
    private void DrawWorld(SpriteBatch spriteBatch, MatchFrameView view, MatchFrameGeometry geometry)
    {
        Rectangle previousScissorRectangle = _graphicsDevice.ScissorRectangle;
        float scale = _settings.RenderScale;
        float zoom = view.Camera.Zoom * scale;
        _world.Begin(_graphicsDevice, scale);
        Point mapSize = WorldRenderTarget.Size(GameSidebarRenderer.GetMapViewportSize(view.Metrics), scale);
        _graphicsDevice.ScissorRectangle = new Rectangle(Point.Zero, mapSize);

        spriteBatch.Begin(
            samplerState: SamplerState.PointClamp,
            rasterizerState: _mapRasterizerState,
            transformMatrix: Matrix.CreateScale(zoom));
        view.Map.ModelView = new ModelView(zoom, _mapRasterizerState,
            _settings.GraphicsQuality, IndustrialPalette.Background,
            _terrain.Select(view.Map.ResolveStyle(_settings.TerrainStyle), _settings.GraphicsQuality));
        DrawMapLayers(spriteBatch, view, geometry);
        DrawUpgradeTargets(spriteBatch, view, geometry);
        DrawEntityDecorations(spriteBatch, view, geometry);
        spriteBatch.End();

        if (view.Session.State is not null)
        {
            spriteBatch.Begin(
                samplerState: SamplerState.LinearClamp,
                rasterizerState: _mapRasterizerState,
                transformMatrix: Matrix.CreateScale(zoom));
            _fogOfWarRenderer.Draw(
                spriteBatch,
                view.Session.State,
                view.Session.LocalPlayerId,
                geometry.VisibleWorldArea);
            spriteBatch.End();
        }

        if (view.PlacementPlannerOverlay is PlacementPlannerDebugOverlay placementPlannerOverlay)
        {
            spriteBatch.Begin(
                samplerState: SamplerState.PointClamp,
                rasterizerState: _mapRasterizerState,
                transformMatrix: Matrix.CreateScale(zoom));
            DrawPlacementPlannerWorldOverlay(
                spriteBatch,
                placementPlannerOverlay,
                geometry.VisibleWorldArea);
            spriteBatch.End();
        }

        _world.End(spriteBatch);
        _graphicsDevice.ScissorRectangle = previousScissorRectangle;
    }

    /// <summary>
    /// Draws the terrain, the entities, and the building preview between them.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="view">The frame being drawn.</param>
    /// <param name="geometry">The shared geometry of this frame.</param>
    /// <remarks>
    /// A placement preview has to appear among the entities rather than above them, which is
    /// why the map is drawn in separate layers while one is open: terrain, entities, the
    /// preview, and only then the overlay layer that covers all of it.
    /// </remarks>
    private void DrawMapLayers(
        SpriteBatch spriteBatch,
        MatchFrameView view,
        MatchFrameGeometry geometry)
    {
        if (view.PlacementPreview is not BuildingPlacementPreview preview)
        {
            view.Map.Draw(
                spriteBatch,
                geometry.VisibleWorldArea,
                animationElapsedTime: view.AnimationElapsedTime,
                visibleEntityIds: geometry.VisibleEntityIds);
            return;
        }

        IReadOnlyList<GameEntity> orderedEntities = EntityRenderer.PrepareEntities(
            view.Map.Level.Map.Entities, geometry.VisibleEntityIds);
        view.Map.DrawPrepared(
            spriteBatch,
            geometry.VisibleWorldArea,
            orderedEntities,
            animationElapsedTime: view.AnimationElapsedTime,
            visibleEntityIds: geometry.VisibleEntityIds,
            buildingPreview: (preview.DefinitionId, preview.OwnerId, preview.Position, preview.Placement.CanPlace));
        DrawPlacementTiles(spriteBatch, preview, geometry.VisibleWorldArea);
    }

    /// <summary>
    /// Draws upgrade bars, repair indicators, selection markers and gathering-point lines.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="view">The frame being drawn.</param>
    /// <param name="geometry">The shared geometry of this frame.</param>
    private void DrawEntityDecorations(
        SpriteBatch spriteBatch,
        MatchFrameView view,
        MatchFrameGeometry geometry)
    {
        IReadOnlySet<Rectangle> activeUpgradeTargetBounds = view.Session.State is not null
            ? GetActiveUpgradeTargetBounds(view.Session.State, geometry.VisibleEntityIds)
            : new HashSet<Rectangle>();
        if (view.Session.State is not null)
        {
            DrawBuildingUpgradeProgressBars(
                spriteBatch,
                view.Session.State,
                geometry.VisibleWorldArea,
                geometry.VisibleEntityIds);
            _repairOverlay.Collect(view.Session.State.Map, geometry.VisibleEntityIds);
            _repairOverlay.Draw(spriteBatch, _cursorRenderer, geometry.VisibleWorldArea,
                view.Camera.UserZoom, view.AnimationElapsedTime, view.SelectedEntityStatuses, activeUpgradeTargetBounds);
        }

        // Every unit of one route carries the same identifier, so drawing the first of them
        // turns a whole selected group into a single path instead of a bundle of lines.
        var drawnRoutePathIds = new HashSet<uint>();
        foreach (EntitySelectionStatus selectionStatus in view.SelectedEntityStatuses)
        {
            // A building that is being upgraded already shows a bar below itself, so its
            // selection marker moves up instead of drawing over it.
            int bottomReservedHeight = activeUpgradeTargetBounds.Contains(
                selectionStatus.WorldBounds)
                ? BuildingUpgradeProgressBarLayout.Height + 1
                : 0;
            DrawEntityStatus(
                spriteBatch,
                selectionStatus,
                geometry.VisibleWorldArea,
                bottomReservedHeight);
            DrawRallyPointLine(
                spriteBatch,
                selectionStatus,
                geometry.VisibleWorldArea,
                view.AnimationElapsedTime);
            if (drawnRoutePathIds.Add(selectionStatus.RoutePathId))
            {
                DrawRouteLine(
                    spriteBatch,
                    selectionStatus,
                    geometry.VisibleWorldArea,
                    view.AnimationElapsedTime);
            }
        }
    }

    /// <summary>
    /// Draws everything that lives in screen coordinates above the map.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="view">The frame being drawn.</param>
    /// <param name="geometry">The shared geometry of this frame.</param>
    private void DrawInterface(
        SpriteBatch spriteBatch,
        SpriteFont font,
        MatchFrameView view,
        MatchFrameGeometry geometry)
    {
        spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        if (view.PlacementPlannerOverlay is PlacementPlannerDebugOverlay placementPlannerOverlay)
        {
            DrawPlacementPlannerLabels(
                spriteBatch,
                font,
                placementPlannerOverlay,
                GameSidebarRenderer.GetMapViewportBounds(view.Metrics),
                geometry.VisibleWorldArea,
                view.Camera.Zoom,
                view.Metrics);
        }

        if (view.ShowDebugOverlay)
        {
            DrawDebugOverlay(
                spriteBatch,
                font,
                view.Session,
                view.PerformanceMetrics,
                view.Metrics);
        }

        if (view.EntitySelectionRectangle is Rectangle selectionRectangle)
        {
            DrawDashedSelectionRectangle(spriteBatch, selectionRectangle, view.Metrics.Scale);
        }

        if (view.TargetSelectionFeedback is TargetSelectionFeedback targetFeedback)
        {
            _cursorRenderer.DrawTargetConfirmation(
                spriteBatch,
                GetTargetScreenPosition(
                    targetFeedback.WorldPosition,
                    geometry.VisibleWorldArea,
                    GameSidebarRenderer.GetMapViewportBounds(view.Metrics),
                    view.Camera.Zoom),
                view.AnimationElapsedTime - targetFeedback.AnimationStartTime,
                view.Metrics.Scale);
        }

        if (view.Session.State is not null && geometry.LocalProductionPlayer is not null)
        {
            _sidebarRenderer.SetProductionContext(
                view.Session.State.Map,
                geometry.LocalProductionPlayer,
                view.Session.State.Production.Orders,
                view.Session.State.Production.PrototypeDesigns);
        }

        if (_sidebarRenderer.IsMinimapVisible)
        {
            _minimapRenderer.Draw(
                spriteBatch,
                _pixel,
                _fogOfWarRenderer,
                view,
                geometry.VisibleWorldArea);
        }

        spriteBatch.End();

        DrawControlHint(spriteBatch, font, view);
        _sidebarRenderer.Draw(spriteBatch, _resourceFont, _pixel, view.Metrics);

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        _cursorRenderer.DrawCursor(
            spriteBatch,
            view.CursorMode,
            view.PointerPosition,
            view.AnimationElapsedTime,
            view.Metrics.Scale);
        spriteBatch.End();
    }

    /// <summary>
    /// Draws the resource counter, the one element read as text rather than as pixels.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="view">The frame being drawn.</param>
    /// <param name="geometry">The shared geometry of this frame.</param>
    private void DrawResourceCounter(
        SpriteBatch spriteBatch,
        MatchFrameView view,
        MatchFrameGeometry geometry)
    {
        if (geometry.LocalProductionPlayer is null)
        {
            return;
        }

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        GameResourceCounterRenderer.Draw(
            spriteBatch,
            _resourceFont,
            _pixel,
            geometry.LocalProductionPlayer.Resources,
            view.Metrics);
        spriteBatch.End();
    }

    /// <summary>
    /// Draws the collision shapes of the diagnostic overlay.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="view">The frame being drawn.</param>
    /// <param name="geometry">The shared geometry of this frame.</param>
    private void DrawCollisionOverlayPass(
        SpriteBatch spriteBatch,
        MatchFrameView view,
        MatchFrameGeometry geometry)
    {
        if (!view.ShowDebugOverlay || view.Session.State is null)
        {
            return;
        }

        spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        DrawCollisionOverlay(
            spriteBatch,
            view.Session.State,
            geometry.VisibleWorldArea,
            GameSidebarRenderer.GetMapViewportBounds(view.Metrics),
            view.Camera.Zoom,
            geometry.VisibleEntityIds);
        spriteBatch.End();
    }

    /// <summary>
    /// Gets the entity identifiers visible to one local player, cached between simulation ticks.
    /// </summary>
    /// <param name="state">The current deterministic game state.</param>
    /// <param name="playerId">The observing local player.</param>
    /// <returns>A filter set, or <see langword="null"/> when fog is disabled.</returns>
    private IReadOnlySet<Guid>? GetVisibleEntityIds(LockstepGameState state, int playerId)
    {
        if (state.FogOfWar.Mode == MultiplayerFogOfWarMode.Off)
        {
            return null;
        }

        if (ReferenceEquals(_visibleEntityState, state) &&
            ReferenceEquals(_visibleFogState, state.FogOfWar) &&
            _visibleEntityTick == state.CurrentTick &&
            _visibleEntityPlayerId == playerId)
        {
            return _visibleEntityIds;
        }

        _visibleEntityIds.Clear();
        foreach (GameEntity entity in state.Map.Entities)
        {
            if (state.FogOfWar.IsEntityVisible(playerId, entity, state.Match))
            {
                _visibleEntityIds.Add(entity.Id);
            }
        }

        _visibleEntityState = state;
        _visibleFogState = state.FogOfWar;
        _visibleEntityTick = state.CurrentTick;
        _visibleEntityPlayerId = playerId;
        return _visibleEntityIds;
    }

    /// <summary>
    /// Converts an issued world target to its current screen position.
    /// </summary>
    /// <param name="worldPosition">The target position in world pixels.</param>
    /// <param name="visibleWorldArea">The currently visible world rectangle.</param>
    /// <param name="mapViewport">The map viewport in screen pixels.</param>
    /// <param name="zoom">The current world-to-screen zoom.</param>
    /// <returns>The target position in screen pixels.</returns>
    private static Vector2 GetTargetScreenPosition(
        Point worldPosition,
        Rectangle visibleWorldArea,
        Rectangle mapViewport,
        float zoom) =>
        new(
            mapViewport.X + (worldPosition.X - visibleWorldArea.X) * zoom,
            mapViewport.Y + (worldPosition.Y - visibleWorldArea.Y) * zoom);

    /// <summary>
    /// Returns the display color associated with one CCS player-color index.
    /// </summary>
    /// <param name="colorIndex">The zero-based player color.</param>
    /// <returns>The corresponding display color.</returns>
    internal static Color GetPlayerColor(int colorIndex) => PlayerColors.Get(colorIndex);

    /// <summary>
    /// Releases textures owned by the renderer.
    /// </summary>
    public void Dispose()
    {
        _world.Dispose();
        _fogOfWarRenderer.Dispose();
        _minimapRenderer.Dispose();
        _terrain.Dispose();
        _mapRasterizerState.Dispose();
        _sidebarRenderer.Dispose();
    }

    /// <summary>
    /// Gets the screen-space rectangles covering every tile required by a building preview.
    /// </summary>
    /// <param name="preview">The current placement preview.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    /// <returns>The required tile rectangles relative to the visible world area.</returns>
    internal static IReadOnlyList<Rectangle> GetPlacementTileBounds(
        BuildingPlacementPreview preview,
        Rectangle visibleWorldArea)
    {
        var bounds = new List<Rectangle>(preview.Placement.Tiles.Count);
        foreach (BuildingPlacementTile tile in preview.Placement.Tiles)
        {
            bounds.Add(new Rectangle(
                tile.Column * MapTile.WidthInPixels - visibleWorldArea.X,
                tile.Row * MapTile.HeightInPixels - visibleWorldArea.Y,
                MapTile.WidthInPixels,
                MapTile.HeightInPixels));
        }

        return bounds;
    }

    /// <summary>
    /// Gets whether each row-major preview tile should use the valid placement color.
    /// </summary>
    /// <param name="preview">The current placement preview.</param>
    /// <returns>One validity value for every footprint tile.</returns>
    internal static IReadOnlyList<bool> GetPlacementTileValidity(BuildingPlacementPreview preview) =>
        preview.Placement.Tiles
            .Select(tile => preview.Placement.MeetsPlacementWideRules && tile.CanPlace)
            .ToArray();
}
