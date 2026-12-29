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

using Microsoft.Xna.Framework;
using GameToolsUi;
using Microsoft.Xna.Framework.Graphics;
using GameCoreLib.Helper;
using GameCoreLib.LevelFiles;
using GameCoreLib.Render;
using Microsoft.Extensions.Logging;

namespace MapEditorApp;

/// <summary>
/// Hosts the MonoGame application and coordinates the editor UI and ImGui renderer.
/// </summary>
internal sealed class MapEditorApplication : Game
{

    private readonly GraphicsDeviceManager _graphics;
    private readonly ILogger<MapEditorApplication> _logger;
    private ImGuiRenderer? _imGuiRenderer;
    private EditorUi? _editorUi;
    private SpriteBatch? _spriteBatch;
    private TerrainAttributeIconAtlas? _terrainAttributeIconAtlas;
    private TerrainRenderer? _terrain;
    private TerrainAttributeRenderer? _terrainAttributeRenderer;
    private RenderableLevel? _renderableLevel;
    private RenderTarget2D? _mapRenderTarget;
    private nint _mapTextureId;

    /// <summary>
    /// Initializes a new map editor game with the default window and rendering settings.
    /// </summary>
    /// <param name="logger">The logger for editor lifecycle and file operations.</param>
    public MapEditorApplication(ILogger<MapEditorApplication> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1440,
            PreferredBackBufferHeight = 900,
            SynchronizeWithVerticalRetrace = true,
        };

        Window.Title = "Crush, Conquer and Exterminate - Map Editor";
        Window.AllowUserResizing = true;
        IsMouseVisible = true;
        IsFixedTimeStep = false;
    }

    /// <summary>
    /// Creates the ImGui renderer and the editor UI after the graphics device is ready.
    /// </summary>
    protected override void LoadContent()
    {
        _logger.LogInformation("Initializing map editor content");
        LogMonoGameStartupReport();
        _imGuiRenderer = new ImGuiRenderer(this);
        _spriteBatch = new SpriteBatch(GraphicsDevice);
        _terrainAttributeIconAtlas = TerrainAttributeIconAtlas.Load(GraphicsDevice);
        _terrain = new TerrainRenderer(GraphicsDevice);
        _terrainAttributeRenderer = new TerrainAttributeRenderer(_terrainAttributeIconAtlas);
        _editorUi = new EditorUi(Exit, LoadMap, SaveMap);

    }

    /// <summary>
    /// Writes the initialized MonoGame graphics environment to the application log.
    /// </summary>
    private void LogMonoGameStartupReport()
    {
        GraphicsAdapter adapter = GraphicsDevice.Adapter;
        DisplayMode displayMode = adapter.CurrentDisplayMode;
        PresentationParameters presentation = GraphicsDevice.PresentationParameters;
        string monoGameVersion = typeof(Game)
            .Assembly
            .GetName()
            .Version?
            .ToString() ?? "unknown";

        _logger.LogInformation(
            "MonoGame startup report: version {MonoGameVersion}, adapter {AdapterDescription}, " +
            "profile {GraphicsProfile}, display {DisplayWidth}x{DisplayHeight} {DisplayFormat}, " +
            "back buffer {BackBufferWidth}x{BackBufferHeight} {BackBufferFormat}, " +
            "depth format {DepthFormat}, MSAA {MultiSampleCount}, full screen {IsFullScreen}, " +
            "presentation interval {PresentationInterval}, asset directory {AssetDirectory}",
            monoGameVersion,
            adapter.Description,
            GraphicsDevice.GraphicsProfile,
            displayMode.Width,
            displayMode.Height,
            displayMode.Format,
            presentation.BackBufferWidth,
            presentation.BackBufferHeight,
            presentation.BackBufferFormat,
            presentation.DepthStencilFormat,
            presentation.MultiSampleCount,
            presentation.IsFullScreen,
            presentation.PresentationInterval,
            GameAssetLocator.GetWritableAssetsDirectory());
    }

    /// <summary>
    /// Draws one complete ImGui frame and presents it through MonoGame.
    /// </summary>
    /// <param name="gameTime">Timing information for the current frame.</param>
    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(new Color(24, 26, 31));

        if (_imGuiRenderer is not null && _editorUi is not null)
        {
            _imGuiRenderer.BeginLayout(gameTime);
            _editorUi.Draw();
            RenderMapCanvas();
            _imGuiRenderer.EndLayout();
        }

        base.Draw(gameTime);
    }

    /// <summary>
    /// Releases resources owned by the editor game.
    /// </summary>
    /// <param name="disposing">
    /// <see langword="true"/> to release managed resources; otherwise, <see langword="false"/>.
    /// </param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_mapTextureId != nint.Zero)
            {
                _imGuiRenderer?.UnbindTexture(_mapTextureId);
            }

            _mapRenderTarget?.Dispose();
            _renderableLevel?.Dispose();
            _terrain?.Dispose();
            _terrainAttributeIconAtlas?.Dispose();
            _spriteBatch?.Dispose();
            _imGuiRenderer?.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>
    /// Loads a native CCE level and replaces the level currently owned by the editor.
    /// </summary>
    /// <param name="filePath">The native CCE level path.</param>
    private void LoadMap(string filePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        _logger.LogInformation("Loading map from {MapPath}", fullPath);
        RenderableLevel? loadedLevel = null;
        try
        {
            loadedLevel = GameLevelLoader.Load(GraphicsDevice, fullPath);

            _editorUi?.SetLoadedLevel(fullPath, loadedLevel.Level);
            RenderableLevel? previousLevel = _renderableLevel;
            _renderableLevel = loadedLevel;
            loadedLevel = null;
            previousLevel?.Dispose();
            _logger.LogInformation(
                "Loaded map {MapPath} with {EntityCount} entities",
                fullPath,
                _renderableLevel.Level.Map.Entities.Count);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not load map from {MapPath}", fullPath);
            throw;
        }
        finally
        {
            loadedLevel?.Dispose();
        }
    }

    /// <summary>
    /// Saves the currently loaded level as a native CCE level file.
    /// </summary>
    /// <param name="filePath">The destination file path.</param>
    private void SaveMap(string filePath)
    {
        if (_renderableLevel is null)
        {
            throw new InvalidOperationException("No map is loaded.");
        }

        string destinationPath = Path.GetFullPath(filePath);
        _logger.LogInformation("Saving map to {MapPath}", destinationPath);
        try
        {
            GameLevelSaver.Save(destinationPath, _renderableLevel);
            _editorUi?.SetSavedMapPath(destinationPath);
            _logger.LogInformation("Saved map to {MapPath}", destinationPath);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Could not save map to {MapPath}", destinationPath);
            throw;
        }
    }

    /// <summary>
    /// Renders the visible part of the current map into the ImGui map canvas.
    /// </summary>
    private void RenderMapCanvas()
    {
        if (_renderableLevel is null || _editorUi is null || _spriteBatch is null)
        {
            return;
        }

        int targetWidth = Math.Max(1, (int)MathF.Ceiling(_editorUi.MapViewSize.X));
        int targetHeight = Math.Max(1, (int)MathF.Ceiling(_editorUi.MapViewSize.Y));
        EnsureMapRenderTarget(targetWidth, targetHeight);

        float zoom = _editorUi.Zoom;
        int visibleWidth = Math.Max(1, (int)MathF.Ceiling(targetWidth / zoom));
        int visibleHeight = Math.Max(1, (int)MathF.Ceiling(targetHeight / zoom));
        Rectangle visibleWorldArea = new(
            (int)_editorUi.CameraPosition.X,
            (int)_editorUi.CameraPosition.Y,
            visibleWidth,
            visibleHeight);

        GraphicsDevice.SetRenderTarget(_mapRenderTarget);
        try
        {
            GraphicsDevice.Clear(new Color(20, 23, 28));

            _spriteBatch.Begin(
                samplerState: SamplerState.PointClamp,
                transformMatrix: Matrix.CreateScale(zoom));
            try
            {
                _renderableLevel.ModelView = new ModelView(zoom, RasterizerState.CullCounterClockwise,
                    Terrain: _terrain!.Select(_editorUi.TerrainStyle, GraphicsQuality.Medium));
                GraphicsDevice.ScissorRectangle = GraphicsDevice.Viewport.Bounds;
                _renderableLevel.Draw(
                    _spriteBatch,
                    visibleWorldArea,
                    _editorUi.ShowTerrainLayer,
                    _editorUi.ShowOverlayLayer,
                    _editorUi.ShowEntities);

                if (_editorUi.ShowTerrainAttributeLayer)
                {
                    _terrainAttributeRenderer!.Draw(
                        _spriteBatch,
                        _renderableLevel.Level.Map,
                        visibleWorldArea);
                }
            }
            finally
            {
                _spriteBatch.End();
            }
        }
        finally
        {
            GraphicsDevice.SetRenderTarget(null);
        }
    }

    /// <summary>
    /// Creates or resizes the render target used by the map canvas.
    /// </summary>
    /// <param name="width">The required target width in pixels.</param>
    /// <param name="height">The required target height in pixels.</param>
    private void EnsureMapRenderTarget(int width, int height)
    {
        if (_mapRenderTarget is not null &&
            _mapRenderTarget.Width == width &&
            _mapRenderTarget.Height == height)
        {
            return;
        }

        RenderTarget2D? oldRenderTarget = _mapRenderTarget;
        _mapRenderTarget = new RenderTarget2D(
            GraphicsDevice,
            width,
            height,
            false,
            SurfaceFormat.Color,
            DepthFormat.Depth24);

        if (_mapTextureId == nint.Zero)
        {
            _mapTextureId = _imGuiRenderer!.BindTexture(_mapRenderTarget);
            _editorUi!.SetMapTexture(_mapTextureId);
        }
        else
        {
            _imGuiRenderer!.ReplaceTexture(_mapTextureId, _mapRenderTarget);
        }

        oldRenderTarget?.Dispose();
    }
}
