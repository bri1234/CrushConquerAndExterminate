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
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Draws the toggled minimap in the lower left corner of the map viewport.
/// </summary>
internal sealed class MinimapRenderer : IDisposable
{
    private MinimapSize _terrainBakeSize;

    private static readonly Color UnexploredColor = Color.Black;
    private static readonly Color OuterFrameColor = new(115, 115, 115);
    private static readonly Color InnerFrameColor = new(82, 82, 82);
    private static readonly Color ViewportRectangleColor = Color.White;

    private readonly GraphicsDevice _graphicsDevice;
    private RenderTarget2D? _terrain;
    private RenderableLevel? _terrainSource;
    private TerrainStyle _style;

    /// <summary>
    /// Creates the minimap renderer for the active graphics device.
    /// </summary>
    /// <param name="graphicsDevice">The device owning the terrain render target.</param>
    internal MinimapRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _graphicsDevice = graphicsDevice;
    }

    /// <summary>
    /// Renders the scaled terrain of a newly selected map into the cached texture.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used to render map tiles.</param>
    /// <param name="map">The level shown on the minimap.</param>
    /// <remarks>
    /// This changes the render target and must therefore run before the frame's first
    /// <see cref="SpriteBatch.Begin()"/>, the way the lobby map preview does it.
    /// </remarks>
    /// <param name="style">The applied terrain preference.</param>
    /// <param name="mapLevel">Headquarters upgrade level controlling terrain resolution.</param>
    internal void Prepare(SpriteBatch spriteBatch, RenderableLevel map, TerrainStyle style, int mapLevel = 5)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(map);
        MinimapSize resolution = (MinimapSize)Math.Clamp(mapLevel - 1, 0, (int)MinimapSize.Huge);
        if (ReferenceEquals(map, _terrainSource) && style == _style && resolution == _terrainBakeSize)
        {
            return;
        }

        _terrain?.Dispose();
        _terrain = null;
        _terrainSource = null;

        Point size = MinimapLayout.GetContentSizeInReferencePixels(map.Level, resolution);
        Rectangle world = MultiplayerMapRules.GetVisibleWorldBounds(map.Level);
        var terrain = new RenderTarget2D(
            _graphicsDevice,
            size.X,
            size.Y,
            false,
            SurfaceFormat.Color,
            DepthFormat.None,
            0,
            RenderTargetUsage.PreserveContents);

        try
        {
            _graphicsDevice.SetRenderTarget(terrain);
            _graphicsDevice.Clear(UnexploredColor);
            TerrainOverview.Draw(spriteBatch, map, world, size, style);
            _terrainBakeSize = resolution;
            _style = style;
            _terrain = terrain;
            _terrainSource = map;
        }
        catch
        {
            terrain.Dispose();
            throw;
        }
        finally
        {
            _graphicsDevice.SetRenderTarget(null);
        }
    }

    /// <summary>
    /// Draws the complete minimap panel.
    /// </summary>
    /// <param name="spriteBatch">The active screen-space sprite batch.</param>
    /// <param name="pixel">The shared single-pixel texture.</param>
    /// <param name="fogOfWar">The fog renderer whose tile texture is reused.</param>
    /// <param name="view">The frame being drawn.</param>
    /// <param name="visibleWorldArea">The world rectangle the map viewport shows.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        FogOfWarRenderer fogOfWar,
        MatchFrameView view,
        Rectangle visibleWorldArea)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(pixel);
        ArgumentNullException.ThrowIfNull(fogOfWar);
        ArgumentNullException.ThrowIfNull(view);
        if (_terrain is null || view.Session.State is not LockstepGameState state)
        {
            return;
        }

        GameLevel level = view.Map.Level;
        MinimapSize size = MinimapLayout.GetEffectiveSize(
            view.Metrics,
            level,
            view.MinimapSize);
        Rectangle panelBounds = MinimapLayout.GetPanelBounds(view.Metrics, level, size);
        Rectangle contentBounds = MinimapLayout.GetContentBounds(view.Metrics, level, size);
        if (contentBounds.Width <= 0 || contentBounds.Height <= 0)
        {
            return;
        }

        DrawFrame(spriteBatch, pixel, panelBounds, view.Metrics.ScalePixels(
            MinimapLayout.BorderThickness));
        spriteBatch.Draw(_terrain, contentBounds, Color.White);
        fogOfWar.DrawScaled(
            spriteBatch,
            state,
            view.Session.LocalPlayerId,
            contentBounds,
            MultiplayerMapRules.GetVisibleWorldBounds(level));
        DrawContacts(
            spriteBatch,
            pixel,
            state,
            level,
            contentBounds,
            view.Session.LocalPlayerId,
            WeaponsBuildingLevel.Get(state.Map, view.Session.LocalPlayerId));
        DrawViewportRectangle(
            spriteBatch,
            pixel,
            MinimapLayout.GetViewportRectangle(contentBounds, level, visibleWorldArea),
            Math.Max(1, view.Metrics.ScalePixels(1)));
    }

    /// <summary>
    /// Releases the cached terrain texture.
    /// </summary>
    public void Dispose()
    {
        _terrain?.Dispose();
        _terrain = null;
        _terrainSource = null;
    }

    /// <summary>
    /// Draws the two-tone bevel frame around the minimap.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="pixel">The shared single-pixel texture.</param>
    /// <param name="panelBounds">The panel including its frame.</param>
    /// <param name="borderThickness">The scaled frame thickness.</param>
    private static void DrawFrame(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        Rectangle panelBounds,
        int borderThickness)
    {
        int outerThickness = Math.Max(1, borderThickness / 2);
        spriteBatch.Draw(pixel, panelBounds, OuterFrameColor);
        spriteBatch.Draw(
            pixel,
            new Rectangle(
                panelBounds.X + outerThickness,
                panelBounds.Y + outerThickness,
                panelBounds.Width - 2 * outerThickness,
                panelBounds.Height - 2 * outerThickness),
            InnerFrameColor);
    }

    /// <summary>
    /// Draws one dot per entity the observing player may see.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="pixel">The shared single-pixel texture.</param>
    /// <param name="state">The current deterministic game state.</param>
    /// <param name="level">The level shown on the minimap.</param>
    /// <param name="contentBounds">The drawn map area of the minimap.</param>
    /// <param name="observerPlayerId">The player looking at the minimap.</param>
    /// <param name="radarLevel">Weapons building level for contact detection.</param>
    private static void DrawContacts(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        LockstepGameState state,
        GameLevel level,
        Rectangle contentBounds,
        int observerPlayerId,
        int radarLevel)
    {
        Dictionary<int, Color> colorsByPlayerId = level.Players.ToDictionary(
            player => player.Id,
            player => MultiplayerGameRenderer.GetPlayerColor(player.ColorIndex));
        foreach (GameEntity entity in state.Map.Entities)
        {
            if (radarLevel == 0 && entity is MobileEntity)
            {
                continue;
            }

            if (!MinimapContactFilter.IsContactVisible(
                    entity,
                    observerPlayerId,
                    radarLevel >= 2,
                    state.FogOfWar,
                    state.Match,
                    hasLongRangeRadar: radarLevel >= 3) ||
                !colorsByPlayerId.TryGetValue(entity.OwnerId, out Color color) ||
                MinimapLayout.GetDotBounds(contentBounds, level, entity.Position)
                    is not Rectangle dot)
            {
                continue;
            }

            spriteBatch.Draw(pixel, dot, color);
        }
    }

    /// <summary>
    /// Draws the outline of the world area the map viewport currently shows.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="pixel">The shared single-pixel texture.</param>
    /// <param name="bounds">The camera rectangle in screen coordinates.</param>
    /// <param name="thickness">The scaled outline thickness.</param>
    private static void DrawViewportRectangle(
        SpriteBatch spriteBatch,
        Texture2D pixel,
        Rectangle bounds,
        int thickness)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        spriteBatch.Draw(
            pixel,
            new Rectangle(bounds.X, bounds.Y, bounds.Width, thickness),
            ViewportRectangleColor);
        spriteBatch.Draw(
            pixel,
            new Rectangle(bounds.X, bounds.Bottom - thickness, bounds.Width, thickness),
            ViewportRectangleColor);
        spriteBatch.Draw(
            pixel,
            new Rectangle(bounds.X, bounds.Y, thickness, bounds.Height),
            ViewportRectangleColor);
        spriteBatch.Draw(
            pixel,
            new Rectangle(bounds.Right - thickness, bounds.Y, thickness, bounds.Height),
            ViewportRectangleColor);
    }
}
