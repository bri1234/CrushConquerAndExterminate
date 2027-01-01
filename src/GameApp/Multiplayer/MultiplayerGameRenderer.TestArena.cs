/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameApp.GameScreen;
using GameApp.BuildingInteraction;
using GameApp.UI;
using GameCoreLib.Buildings;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>Draws test-arena terrain and diagnostics without a multiplayer session.</summary>
internal sealed partial class MultiplayerGameRenderer
{
    /// <summary>Draws one test-arena frame without requiring a multiplayer session.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font used for diagnostics.</param>
    /// <param name="map">The static or simulated level being inspected.</param>
    /// <param name="camera">The test-arena camera.</param>
    /// <param name="overlay">The optional placement-planner diagnostics.</param>
    /// <param name="status">The current scenario and simulation state.</param>
    /// <param name="animationElapsedTime">The time used for entity animation.</param>
    /// <param name="resources">The selected bot's live resources, or null for a static scenario.</param>
    /// <param name="state">The simulated world supplying active upgrade orders, or null for static placement.</param>
    /// <param name="selectionStatus">The inspected real building's current health and technology.</param>
    /// <param name="metrics">The viewport and interface scale.</param>
    /// <returns>The screen pixels reserved for resources and the arena status header.</returns>
    internal int DrawTestArena(
        SpriteBatch spriteBatch,
        SpriteFont font,
        RenderableLevel map,
        GameMapCamera camera,
        PlacementPlannerDebugOverlay? overlay,
        string status,
        TimeSpan animationElapsedTime,
        int? resources,
        LockstepGameState? state,
        EntitySelectionStatus? selectionStatus,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(status);

        Rectangle mapViewport = metrics.Viewport.Bounds;
        Rectangle visibleWorldArea = camera.GetVisibleWorldArea(
            mapViewport.Size,
            MultiplayerMapRules.GetVisibleWorldBounds(map.Level));
        Rectangle previousScissorRectangle = _graphicsDevice.ScissorRectangle;
        float zoom = camera.Zoom * _settings.RenderScale;
        _world.Begin(_graphicsDevice, _settings.RenderScale);
        _graphicsDevice.ScissorRectangle = _graphicsDevice.Viewport.Bounds;

        spriteBatch.Begin(
            samplerState: SamplerState.PointClamp,
            rasterizerState: _mapRasterizerState,
            transformMatrix: Matrix.CreateScale(zoom));
        map.ModelView = new ModelView(zoom, _mapRasterizerState,
            _settings.GraphicsQuality, IndustrialPalette.Background,
            _terrain.Select(map.ResolveStyle(_settings.TerrainStyle), _settings.GraphicsQuality));
        map.Draw(
            spriteBatch,
            visibleWorldArea,
            animationElapsedTime: animationElapsedTime);
        if (overlay is not null)
        {
            DrawPlacementPlannerWorldOverlay(spriteBatch, overlay, visibleWorldArea);
            DrawPlacementPlannerBuildings(
                spriteBatch,
                map,
                overlay,
                visibleWorldArea,
                animationElapsedTime);
        }

        IReadOnlySet<Rectangle>? upgrades = null;
        if (state is not null)
        {
            upgrades = GetActiveUpgradeTargetBounds(state, visibleEntityIds: null);
            DrawBuildingUpgradeProgressBars(spriteBatch, state, visibleWorldArea, visibleEntityIds: null);
            _repairOverlay.Collect(state.Map, visibleIds: null);
            _repairOverlay.Draw(spriteBatch, _cursorRenderer, visibleWorldArea, camera.UserZoom,
                animationElapsedTime, selectionStatus is { } selected ? [selected] : [], upgrades);
        }

        if (selectionStatus is EntitySelectionStatus selection)
        {
            int bottomReservedHeight = upgrades?.Contains(selection.WorldBounds) == true
                ? BuildingUpgradeProgressBarLayout.Height + 1 : 0;
            DrawEntityStatus(spriteBatch, selection, visibleWorldArea, bottomReservedHeight);
        }

        spriteBatch.End();
        _world.End(spriteBatch);

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        DrawTestArenaStartPositions(
            spriteBatch,
            font,
            map,
            overlay?.Playback.StartPositionNumber,
            mapViewport,
            visibleWorldArea,
            camera.Zoom,
            metrics);
        int headerHeight = DrawTestArenaStatus(spriteBatch, font, status, metrics);
        if (overlay is not null)
        {
            DrawPlacementPlannerLabels(
                spriteBatch,
                font,
                overlay,
                mapViewport,
                visibleWorldArea,
                camera.Zoom,
                metrics,
                metrics.Viewport.Y + headerHeight);
        }

        if (resources is int amount)
        {
            GameResourceCounterRenderer.Draw(spriteBatch, _resourceFont, _pixel, amount, metrics);
        }

        spriteBatch.End();
        _graphicsDevice.ScissorRectangle = previousScissorRectangle;
        return headerHeight;
    }

    /// <summary>Draws the numbered start positions with the markers of the lobby minimap.</summary>
    /// <param name="spriteBatch">The active screen-space sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="map">The displayed level.</param>
    /// <param name="selectedStartNumber">The one-based start being planned, if any.</param>
    /// <param name="mapViewport">The map viewport in screen coordinates.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    /// <param name="zoom">The camera zoom from world pixels to screen pixels.</param>
    /// <param name="metrics">The viewport and interface scale.</param>
    private void DrawTestArenaStartPositions(
        SpriteBatch spriteBatch,
        SpriteFont font,
        RenderableLevel map,
        int? selectedStartNumber,
        Rectangle mapViewport,
        Rectangle visibleWorldArea,
        float zoom,
        UiMetrics metrics)
    {
        int markerSize = LobbyMapPreviewRenderer.GetStartMarkerSize(metrics.Scale);
        int frameSize = Math.Max(2, (int)MathF.Round(3 * metrics.Scale));
        IReadOnlyList<StartPosition> starts = map.Level.StartPositions;
        for (int index = 0; index < starts.Count; index++)
        {
            // The world pass only scales camera-relative world pixels, so the same scale maps
            // the start into screen space.
            Vector2 center = new Vector2(
                starts[index].PosX - visibleWorldArea.X,
                starts[index].PosY - visibleWorldArea.Y) * zoom;
            if (!mapViewport.Contains(center))
            {
                continue;
            }

            var markerBounds = new Rectangle(
                (int)center.X - markerSize / 2,
                (int)center.Y - markerSize / 2,
                markerSize,
                markerSize);
            // The marker covers the planner's start marker, so the planned start gets a frame.
            if (index + 1 == selectedStartNumber)
            {
                spriteBatch.Draw(
                    _pixel,
                    new Rectangle(
                        markerBounds.X - frameSize,
                        markerBounds.Y - frameSize,
                        markerBounds.Width + frameSize * 2,
                        markerBounds.Height + frameSize * 2),
                    new Color(35, 225, 255));
            }

            LobbyMapPreviewRenderer.DrawStartPositionMarker(
                spriteBatch,
                font,
                _pixel,
                markerBounds,
                index + 1,
                metrics.Scale);
        }
    }

    /// <summary>Draws the buildings of the visible placement-planner steps as translucent models.</summary>
    /// <param name="spriteBatch">The active world-space sprite batch.</param>
    /// <param name="map">The displayed level, which supplies the building owner.</param>
    /// <param name="overlay">The immutable debug overlay.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    /// <param name="animationElapsedTime">The time used for building animation.</param>
    /// <remarks>
    /// Sprites take their palette and faction art from the owner, so buildings are only drawn when
    /// the displayed level has a player of the planned faction.
    /// </remarks>
    private static void DrawPlacementPlannerBuildings(
        SpriteBatch spriteBatch,
        RenderableLevel map,
        PlacementPlannerDebugOverlay overlay,
        Rectangle visibleWorldArea,
        TimeSpan animationElapsedTime)
    {
        GamePlayer? owner = map.Level.Players.FirstOrDefault(player => player.Faction == overlay.Faction);
        if (owner is null)
        {
            return;
        }

        // Lower buildings are drawn later so their sprites overlap the ones behind them.
        foreach (PlacementPlannerDebugBuilding building in overlay.Playback.Steps
            .SelectMany(step => step.Buildings)
            .OrderBy(building => building.AnchorTile.Y))
        {
            map.DrawBuildingPreview(
                spriteBatch,
                building.DefinitionId,
                owner.Id,
                BuildingDefinitionCatalog.Get(building.DefinitionId).Footprint
                    .GetAnchorPosition(building.AnchorTile.X, building.AnchorTile.Y),
                visibleWorldArea,
                animationElapsedTime);
        }
    }

    /// <summary>Draws the scenario state and available controls below the resource-counter row.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="status">The current scenario state.</param>
    /// <param name="metrics">The viewport and interface scale.</param>
    /// <returns>The bottom of the status header relative to the viewport top, in screen pixels.</returns>
    private int DrawTestArenaStatus(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string status,
        UiMetrics metrics)
    {
        string text = $"{GameText.Get("TEST ARENA")}  |  {status}";
        float scale = 0.42f * metrics.Scale;
        Vector2 size = font.MeasureString(text) * scale;
        int padding = metrics.ScalePixels(8);
        var bounds = new Rectangle(
            metrics.Viewport.X,
            GameResourceCounterRenderer.GetBounds(metrics).Bottom + padding,
            Math.Min(metrics.Viewport.Width, (int)MathF.Ceiling(size.X) + padding * 2),
            (int)MathF.Ceiling(size.Y) + padding);
        spriteBatch.Draw(_pixel, bounds, new Color(2, 8, 9, 225));
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(bounds.X + padding, bounds.Y + padding / 2f),
            new Color(205, 230, 220),
            0,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0);
        return bounds.Bottom - metrics.Viewport.Y;
    }
}
