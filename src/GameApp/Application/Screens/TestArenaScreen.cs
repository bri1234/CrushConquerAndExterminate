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

using GameAi.AiBotArgon;
using GameApp.Assets;
using GameApp.GameScreen;
using GameApp.Multiplayer;
using GameApp.UI;
using GameApp.Simulation;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using GameRecordingLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GameApp.Application.Screens;

/// <summary>Displays static AI diagnostics or a locally simulated computer player.</summary>
internal sealed class TestArenaScreen : ApplicationScreenBase, IDisposable
{
    private const string InitialMapName = "MLTI_02";
    private const float MouseWheelDeltaPerStep = 120f;
    private const int MaximumTicksPerFrame = 20;

    /// <summary>The slot of the simulated computer player, which diagnostic observers take as their perspective.</summary>
    internal const int BotPlayerId = 1;
    private static readonly PlacementPlannerDebugLayer[] InitialPlacementLayers =
        [PlacementPlannerDebugLayer.CampSites, PlacementPlannerDebugLayer.Camp];

    private readonly GameMapCamera _camera = new();
    private readonly TestArenaSelectionController _selection = new();
    private readonly PlacementPlannerPlaybackController _placementPlannerDebug =
        new(HeadquartersSiteDebugRunner.Run);
    private MultiplayerGameRenderer? _renderer;
    private MultiplayerMapCatalog? _maps;
    private RenderableLevel? _templateMap;
    private RenderableLevel? _displayMap;
    private HeadlessMatch? _match;
    private GameAssetSet? _assets;
    private TestArenaMode _mode;
    private BotArenaOptions _botOptions = BotArenaOptions.Default;
    private int _mapIndex;
    private bool _isPaused;
    private bool _isMapDragging;
    private string? _botMapError;
    private int _topInset;
    private readonly SimulationClock _clock = new(arena: true);
    private readonly string? _recordDirectory;
    private MatchRecorder? _recorder;
    private string? _recordingStatus;

    /// <summary>Creates the arena screen.</summary>
    /// <param name="recordDirectory">
    /// The directory that receives one recording per bot match, or <see langword="null"/> to record nothing.
    /// </param>
    internal TestArenaScreen(string? recordDirectory = null)
    {
        _recordDirectory = recordDirectory;
    }

    /// <summary>Gets the selected bot-arena pacing.</summary>
    internal SimulationSpeed Speed => _clock.Speed;
    private TimeSpan _staticAnimationTime;

    /// <inheritdoc />
    public override ApplicationScreen Id => ApplicationScreen.TestArena;

    /// <summary>Gets the current simulated tick, or zero in the static scenario.</summary>
    internal int CurrentTick => _match?.CurrentTick ?? 0;

    /// <summary>Gets whether the simulated scenario is currently paused.</summary>
    internal bool IsPaused => _isPaused;

    /// <summary>Gets the locally owned bot-arena state for capture between simulation updates.</summary>
    internal GameCoreLib.Multiplayer.LockstepGameState? SimulationState => _match?.State;

    /// <summary>Creates the graphics required to draw the test arena.</summary>
    /// <param name="graphicsDevice">The active graphics device.</param>
    /// <param name="content">The application content manager.</param>
    /// <param name="settings">Live settings shared with the preferences dialog.</param>
    internal void LoadContent(GraphicsDevice graphicsDevice, ContentManager content, GameSettings settings)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        ArgumentNullException.ThrowIfNull(content);
        _renderer = new MultiplayerGameRenderer(graphicsDevice, content, settings);
    }

    /// <summary>
    /// Opens multiplayer map 2, or the first loaded map when it is missing, in the requested
    /// deterministic scenario.
    /// </summary>
    /// <param name="mode">The scenario to open.</param>
    /// <param name="maps">The newly loaded map catalog whose ownership is transferred.</param>
    /// <param name="assets">The runtime sprites used to render map entities.</param>
    /// <param name="metrics">The initial viewport and display scale.</param>
    /// <param name="botOptions">The confirmed bot settings, when entering the bot scenario.</param>
    internal void Enter(
        TestArenaMode mode,
        MultiplayerMapCatalog maps,
        GameAssetSet assets,
        UiMetrics metrics,
        BotArenaOptions? botOptions = null)
    {
        if (mode == TestArenaMode.None)
        {
            throw new ArgumentOutOfRangeException(nameof(mode));
        }

        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(assets);
        Reset();
        _maps = maps;
        _assets = assets;
        _mode = mode;
        _botOptions = botOptions ?? BotArenaOptions.Default;
        string initialMapName = mode == TestArenaMode.Bot
            ? _botOptions.MapName
            : InitialMapName;
        int initialMapIndex = maps.MapNames
            .ToList()
            .FindIndex(name => string.Equals(name, initialMapName, StringComparison.OrdinalIgnoreCase));
        if (mode == TestArenaMode.Bot && initialMapIndex < 0)
        {
            throw new ArgumentException($"The multiplayer map '{initialMapName}' is unavailable.",
                nameof(botOptions));
        }

        OpenMap(Math.Max(0, initialMapIndex), InitialPlacementLayers, metrics);
    }

    /// <summary>Advances map selection, camera input, diagnostic hotkeys, and an optional match.</summary>
    /// <param name="mouseState">The current mouse state.</param>
    /// <param name="previousMouseState">The mouse state from the previous frame.</param>
    /// <param name="keyboard">The edge-triggered keyboard state.</param>
    /// <param name="isActive">Whether this screen currently owns input.</param>
    /// <param name="dragMode">The configured map-drag behavior.</param>
    /// <param name="metrics">The current viewport and display scale.</param>
    /// <param name="elapsed">The elapsed frame time.</param>
    internal void Update(
        MouseState mouseState,
        MouseState previousMouseState,
        KeyboardEdge keyboard,
        bool isActive,
        MapDragMode dragMode,
        UiMetrics metrics,
        TimeSpan elapsed)
    {
        if (_displayMap is null || !isActive)
        {
            _isMapDragging = false;
            return;
        }

        UpdateMapSelection(keyboard, metrics);
        _camera.UpdateDisplayScale(metrics.Scale, GetWorldBounds(), metrics.Viewport.Bounds.Size);
        UpdateCamera(mouseState, previousMouseState, dragMode, metrics);

        if (_mode == TestArenaMode.Bot)
        {
            _placementPlannerDebug.Update(elapsed);
            UpdateBotScenario(keyboard, elapsed);
        }
        else
        {
            _placementPlannerDebug.Update(elapsed);
            UpdatePlacementScenario(keyboard, metrics);
            _staticAnimationTime += elapsed;
        }
    }

    /// <summary>Draws the active arena scenario.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale.</param>
    public override void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics)
    {
        if (_renderer is null || _displayMap is null)
        {
            return;
        }

        int? resources = _match is not null &&
            _match.State.Production.Players.TryGetValue(BotPlayerId, out var player)
                ? player.Resources
                : null;
        _topInset = _renderer.DrawTestArena(
            spriteBatch,
            font,
            _displayMap,
            _camera,
            _placementPlannerDebug.Overlay,
            CreateStatusText(),
            GetAnimationTime(),
            resources,
            _match?.State,
            _selection.GetStatus(),
            metrics);
    }

    /// <summary>Selects real buildings below the status bar without changing the simulation.</summary>
    public override void ProcessLeftClick(Point mousePosition, UiMetrics metrics)
    {
        if (_displayMap is null || mousePosition.Y < metrics.Viewport.Y + _topInset)
        {
            return;
        }

        _selection.SelectAt(mousePosition, metrics.Viewport.Bounds,
            _camera.GetVisibleWorldArea(metrics.Viewport.Bounds.Size, GetWorldBounds()), _camera.Zoom);
    }

    /// <summary>Releases the active maps and graphics.</summary>
    public void Dispose()
    {
        Reset();
        _renderer?.Dispose();
    }

    /// <summary>Stops the current scenario and releases its map catalog.</summary>
    internal void Reset()
    {
        _selection.Reset();
        CompleteRecording();
        _displayMap?.Dispose();
        _displayMap = null;
        _templateMap = null;
        _match = null;
        _assets = null;
        _maps?.Dispose();
        _maps = null;
        _mode = TestArenaMode.None;
        _botOptions = BotArenaOptions.Default;
        _mapIndex = 0;
        _isPaused = false;
        _isMapDragging = false;
        _botMapError = null;
        _clock.ResetElapsed();
        _clock.Speed = SimulationSpeed.Normal;
        _staticAnimationTime = TimeSpan.Zero;
        _placementPlannerDebug.Reset();
        _camera.Reset();
    }

    /// <summary>Switches to the next or previous loaded map with wraparound.</summary>
    /// <param name="keyboard">The current keyboard edge.</param>
    /// <param name="metrics">The active viewport and display scale.</param>
    private void UpdateMapSelection(KeyboardEdge keyboard, UiMetrics metrics)
    {
        int offset = keyboard.IsNewPress(Keys.PageDown) ? 1
            : keyboard.IsNewPress(Keys.PageUp) ? -1
            : 0;
        if (offset == 0 || _maps is null)
        {
            return;
        }

        int mapCount = _maps.MapNames.Count;
        try
        {
            OpenMap(
                (_mapIndex + offset + mapCount) % mapCount,
                _placementPlannerDebug.VisibleLayers,
                metrics);
            _botMapError = null;
        }
        catch (Exception exception) when (_mode == TestArenaMode.Bot &&
            exception is ArgumentException or InvalidOperationException)
        {
            _botMapError = exception.Message;
        }
    }

    /// <summary>Opens one loaded map in the active scenario and centers the camera on it.</summary>
    /// <param name="mapIndex">The zero-based catalog index of the map.</param>
    /// <param name="placementLayers">The diagnostic layers shown in the placement scenario.</param>
    /// <param name="metrics">The active viewport and display scale.</param>
    private void OpenMap(
        int mapIndex,
        IEnumerable<PlacementPlannerDebugLayer> placementLayers,
        UiMetrics metrics)
    {
        if (_maps is null || _assets is null)
        {
            throw new InvalidOperationException("The test-arena maps are not loaded.");
        }

        string mapName = _maps.MapNames[mapIndex];
        RenderableLevel templateMap = _maps.FindMap(mapName)
            ?? throw new InvalidOperationException(
                $"The test-arena map '{mapName}' is unavailable.");
        (HeadlessMatch Match, MatchRecorder? Recorder)? next = _mode == TestArenaMode.Bot
            ? CreateBotMatch(CreateBotSetup(templateMap.Level, mapName, _botOptions), mapName)
            : null;

        _templateMap = templateMap;
        _mapIndex = mapIndex;

        if (_mode == TestArenaMode.Bot)
        {
            ActivateBotMatch(next!.Value.Match, next.Value.Recorder);
            if (_placementPlannerDebug.VisibleLayers.Contains(PlacementPlannerDebugLayer.Towers))
            {
                _placementPlannerDebug.Attach(_templateMap.Level,
                    [PlacementPlannerDebugLayer.Towers], _botOptions.Faction);
            }
        }
        else
        {
            ReplaceDisplayMap(CreatePlacementDisplayLevel(_templateMap.Level));
            _placementPlannerDebug.Attach(_templateMap.Level, placementLayers);
        }

        CenterCamera(metrics);
    }

    /// <summary>Creates a fresh Argon-versus-passive deterministic simulation.</summary>
    private void StartBotScenario()
    {
        if (_maps is null || _templateMap is null)
        {
            throw new InvalidOperationException("The test-arena map is not loaded.");
        }

        string mapName = _maps.MapNames[_mapIndex];
        (HeadlessMatch match, MatchRecorder? recorder) =
            CreateBotMatch(CreateBotSetup(_templateMap.Level, mapName, _botOptions), mapName);
        ActivateBotMatch(match, recorder);
    }

    /// <summary>Creates a bot match together with its recorder when recording is enabled.</summary>
    /// <param name="setup">The match setup.</param>
    /// <param name="mapName">The map of the match, used in the recording directory name.</param>
    /// <returns>The prepared match and its recorder, if any.</returns>
    private (HeadlessMatch Match, MatchRecorder? Recorder) CreateBotMatch(HeadlessMatchSetup setup, string mapName)
    {
        MatchRecorder? recorder = CreateRecorder(mapName);
        try
        {
            return (HeadlessMatch.Create(setup, recorder), recorder);
        }
        catch
        {
            recorder?.Dispose();
            throw;
        }
    }

    /// <summary>Displays a prepared match and resets the arena controls for its first tick.</summary>
    /// <param name="match">The new match.</param>
    /// <param name="recorder">The recorder attached to the new match, if recording is enabled.</param>
    private void ActivateBotMatch(HeadlessMatch match, MatchRecorder? recorder)
    {
        CompleteRecording();
        _recorder = recorder;
        _recordingStatus = recorder is null ? null : $"REC {recorder.OutputDirectory}";
        _match = match;
        ReplaceDisplayMap(CreateDisplayLevel(_match.State,
            _templateMap?.Level ?? throw new InvalidOperationException("The test-arena map is not loaded.")));
        _clock.ResetElapsed();
        _isPaused = false;
    }

    /// <summary>Renders another level with the template tileset and releases the previous one.</summary>
    /// <param name="level">The level to render.</param>
    private void ReplaceDisplayMap(GameLevel level)
    {
        if (_templateMap is null || _assets is null)
        {
            throw new InvalidOperationException("The test-arena map is not loaded.");
        }

        _displayMap?.Dispose();
        _displayMap = new RenderableLevel(level, _templateMap.Tileset) { DefaultStyle = _templateMap.DefaultStyle };
        _selection.Attach(level.Map, _match?.State.Production.Players ?? level.Players
            .Where(player => player.ProductionState is not null)
            .ToDictionary(player => player.Id, player => player.ProductionState!));
    }

    /// <summary>Creates renderer metadata with the map's players and one display player per playable faction.</summary>
    /// <param name="template">The multiplayer map whose terrain, entities, starts, and players are shown.</param>
    /// <returns>A level sharing the template map.</returns>
    /// <remarks>
    /// The map's own players are kept, because map entities such as neutral technology bunkers
    /// reference them. Building sprites take their palette and faction art from the owner, so the
    /// planned camp can only be drawn for a faction that has a player in the displayed level.
    /// </remarks>
    internal static GameLevel CreatePlacementDisplayLevel(GameLevel template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var level = new GameLevel(template.Map);
        foreach (StartPosition startPosition in template.StartPositions)
        {
            level.AddStartPosition(startPosition);
        }

        foreach (GamePlayer player in template.Players)
        {
            level.AddPlayer(player);
        }

        GameSpriteFaction[] factions =
            [GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids];
        int firstDisplayPlayerId = level.Players.Select(player => player.Id).DefaultIfEmpty(0).Max() + 1;
        for (int index = 0; index < factions.Length; index++)
        {
            level.AddPlayer(new GamePlayer(firstDisplayPlayerId + index, factions[index], colorIndex: index));
        }

        return level;
    }

    /// <summary>Creates the deterministic Argon-versus-passive arena configuration.</summary>
    /// <param name="level">The multiplayer map supplying terrain and start positions.</param>
    /// <param name="mapName">The name of the multiplayer map.</param>
    /// <param name="options">The confirmed bot settings, or defaults for a direct test call.</param>
    /// <returns>The complete headless-match setup.</returns>
    internal static HeadlessMatchSetup CreateBotSetup(GameLevel level, string mapName, BotArenaOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapName);
        options ??= BotArenaOptions.Default;
        if (level.StartPositions.Count < 2)
        {
            throw new InvalidOperationException("The bot scenario requires two map starts.");
        }

        return new HeadlessMatchSetup(
            level,
            [
                new HeadlessPlayerSetup(
                    BotPlayerId,
                    options.Faction,
                    teamId: 1,
                    options.Skill,
                    new PlayerAiSelection(options.BotId, options.ConfigurationId)),
                new HeadlessPlayerSetup(
                    2,
                    GameSpriteFaction.Mechanoids,
                    teamId: 2),
            ])
        {
            MapName = mapName,
            RandomSeed = options.RandomSeed,
            StartingForce = HeadlessStartingForce.Standard,
            StartPositionIndices = new Dictionary<int, int>
            {
                [1] = 0,
                [2] = 1,
            },
        };
    }

    /// <summary>Creates renderer metadata around the mutable map owned by a headless match.</summary>
    /// <param name="state">The simulated state whose map is rendered.</param>
    /// <param name="template">The source of start positions and map-player metadata.</param>
    /// <returns>A level whose entities remain the live simulated entities.</returns>
    internal static GameLevel CreateDisplayLevel(
        GameCoreLib.Multiplayer.LockstepGameState state,
        GameLevel template)
    {
        var level = new GameLevel(state.Map);
        foreach (StartPosition startPosition in template.StartPositions)
        {
            level.AddStartPosition(startPosition);
        }

        foreach (var player in state.Production.Players.Values.OrderBy(player => player.PlayerId))
        {
            level.AddPlayer(new GamePlayer(
                player.PlayerId,
                player.Faction,
                colorIndex: player.PlayerId - 1,
                player.Resources,
                player.MaximumTechnologyLevel));
        }

        // Neutral map entities keep their owners; match players take precedence for shared IDs.
        foreach (GamePlayer player in template.Players)
        {
            if (!state.Production.Players.ContainsKey(player.Id))
            {
                level.AddPlayer(player);
            }
        }

        return level;
    }

    /// <summary>Toggles the diagnostic layers and selects the planned faction and start.</summary>
    /// <param name="keyboard">The current keyboard edge.</param>
    /// <param name="metrics">The active viewport and display scale.</param>
    private void UpdatePlacementScenario(KeyboardEdge keyboard, UiMetrics metrics)
    {
        if (keyboard.IsNewPress(Keys.D1))
        {
            _placementPlannerDebug.ToggleLayer(PlacementPlannerDebugLayer.Regions);
        }

        if (keyboard.IsNewPress(Keys.D2))
        {
            _placementPlannerDebug.ToggleLayer(PlacementPlannerDebugLayer.CampSites);
        }

        if (keyboard.IsNewPress(Keys.D3))
        {
            _placementPlannerDebug.ToggleLayer(PlacementPlannerDebugLayer.Camp);
        }

        if (keyboard.IsNewPress(Keys.D4))
        {
            _placementPlannerDebug.ToggleLayer(PlacementPlannerDebugLayer.Towers);
        }

        if (keyboard.IsNewPress(Keys.F))
        {
            _placementPlannerDebug.CycleFaction();
        }

        if (keyboard.IsNewPress(Keys.Tab))
        {
            _placementPlannerDebug.SelectStart(keyboard.IsShiftDown ? -1 : 1);
            CenterCameraOnStart(_placementPlannerDebug.SelectedStartIndex, metrics);
        }
    }

    /// <summary>Handles pause, single-step, restart, and real-time simulation pacing.</summary>
    /// <param name="keyboard">The current keyboard edge.</param>
    /// <param name="elapsed">The elapsed frame time.</param>
    private void UpdateBotScenario(KeyboardEdge keyboard, TimeSpan elapsed)
    {
        if (_match is null)
        {
            return;
        }

        if (keyboard.IsNewPress(Keys.D4))
        {
            if (_placementPlannerDebug.VisibleLayers.Contains(PlacementPlannerDebugLayer.Towers))
            {
                _placementPlannerDebug.Reset();
            }
            else if (_templateMap is not null)
            {
                _placementPlannerDebug.Attach(_templateMap.Level,
                    [PlacementPlannerDebugLayer.Towers], _botOptions.Faction);
            }
        }

        if (SimulationSpeedControls.Read(keyboard, Speed, arena: true) is { } speed)
        {
            _clock.Speed = speed;
        }

        if (keyboard.IsNewPress(Keys.Space))
        {
            _isPaused = !_isPaused;
        }

        if (keyboard.IsNewPress(Keys.R))
        {
            StartBotScenario();
            return;
        }

        if (keyboard.IsNewPress(Keys.F9) && _recorder is not null)
        {
            string snapshot = _recorder.WriteSnapshot(_match);
            _recordingStatus = $"REC {_recorder.OutputDirectory}  |  {GameText.Get("SNAPSHOT")} {Path.GetFileName(snapshot)}";
        }

        if (_match.IsComplete)
        {
            return;
        }

        if (_isPaused && keyboard.IsNewPress(Keys.OemPeriod))
        {
            _match.AdvanceTick();
            return;
        }

        if (_isPaused)
        {
            return;
        }

        int ticks = _clock.TakeTicks(elapsed, MaximumTicksPerFrame);
        for (int index = 0; index < ticks && !_match.IsComplete; index++)
        {
            _match.AdvanceTick();
        }
    }

    /// <summary>Handles mouse-wheel zoom, zoom reset, and right-button map dragging.</summary>
    /// <param name="mouseState">The current mouse state.</param>
    /// <param name="previousMouseState">The previous mouse state.</param>
    /// <param name="dragMode">The configured drag behavior.</param>
    /// <param name="metrics">The current viewport.</param>
    private void UpdateCamera(
        MouseState mouseState,
        MouseState previousMouseState,
        MapDragMode dragMode,
        UiMetrics metrics)
    {
        Point viewportSize = metrics.Viewport.Bounds.Size;
        Rectangle worldBounds = GetWorldBounds();
        int wheelDelta = mouseState.ScrollWheelValue - previousMouseState.ScrollWheelValue;
        if (wheelDelta != 0)
        {
            _camera.ZoomBy(
                wheelDelta / MouseWheelDeltaPerStep,
                mouseState.Position.ToVector2(),
                worldBounds,
                viewportSize);
        }

        if (mouseState.MiddleButton == ButtonState.Pressed &&
            previousMouseState.MiddleButton == ButtonState.Released)
        {
            _camera.ResetZoom(mouseState.Position.ToVector2(), worldBounds, viewportSize);
        }

        _isMapDragging = mouseState.RightButton == ButtonState.Pressed;
        if (_isMapDragging && previousMouseState.RightButton == ButtonState.Pressed)
        {
            _camera.Pan(
                (mouseState.Position - previousMouseState.Position).ToVector2(),
                dragMode,
                worldBounds,
                viewportSize);
        }
    }

    /// <summary>Centers the camera on the first start position of the active map.</summary>
    /// <param name="metrics">The initial viewport and display scale.</param>
    private void CenterCamera(UiMetrics metrics)
    {
        if (_displayMap is null)
        {
            return;
        }

        _camera.Reset(metrics.Scale);
        StartPosition start = _displayMap.Level.StartPositions[0];
        _camera.CenterOn(
            new Vector2(start.PosX, start.PosY),
            GetWorldBounds(),
            metrics.Viewport.Bounds.Size);
    }

    /// <summary>Centers the camera on one zero-based level start position.</summary>
    /// <param name="startIndex">The selected zero-based start index.</param>
    /// <param name="metrics">The active viewport and display scale.</param>
    private void CenterCameraOnStart(int startIndex, UiMetrics metrics)
    {
        if (_displayMap is null || (uint)startIndex >= (uint)_displayMap.Level.StartPositions.Count)
        {
            return;
        }

        StartPosition start = _displayMap.Level.StartPositions[startIndex];
        _camera.CenterOn(
            new Vector2(start.PosX, start.PosY),
            GetWorldBounds(),
            metrics.Viewport.Bounds.Size);
    }

    /// <summary>Gets the playable world rectangle of the displayed multiplayer map.</summary>
    /// <returns>The visible world bounds.</returns>
    private Rectangle GetWorldBounds() => MultiplayerMapRules.GetVisibleWorldBounds(
        _displayMap?.Level ?? throw new InvalidOperationException("No test-arena map is loaded."));

    /// <summary>Gets deterministic animation time for the simulated scenario.</summary>
    /// <returns>The current presentation time.</returns>
    private TimeSpan GetAnimationTime() => _match is null
        ? _staticAnimationTime
        : TimeSpan.FromSeconds((double)_match.CurrentTick / GameRules.TicksPerSecond);

    /// <summary>Builds the compact scenario and keyboard-control description.</summary>
    /// <returns>The status displayed above the map.</returns>
    private string CreateStatusText()
    {
        string map = _maps is null
            ? GameText.Get("NO MAP")
            : $"{_maps.MapNames[_mapIndex]} {_mapIndex + 1}/{_maps.MapNames.Count}";
        string mouse = GameText.Get("WHEEL ZOOM  |  MIDDLE CLICK RESET ZOOM  |  RIGHT DRAG PAN  |  LEFT CLICK INSPECT");
        if (_mode == TestArenaMode.BuildingPlacement)
        {
            return GameText.Format("PLACEMENT  |  {0}  |  PGUP / PGDN MAP  |  TAB / SHIFT+TAB START  |  F FACTION", map) + "\n" +
                GameText.Format("1 REGIONS {0}  |  2 SITES {1}  |  3 CAMP {2}  |  4 TOWERS {3}  |  ESC MENU",
                    FormatLayer(PlacementPlannerDebugLayer.Regions), FormatLayer(PlacementPlannerDebugLayer.CampSites),
                    FormatLayer(PlacementPlannerDebugLayer.Camp), FormatLayer(PlacementPlannerDebugLayer.Towers)) + "\n" +
                mouse;
        }

        string state = GameText.Get(_match?.IsComplete == true ? "COMPLETE" : _isPaused ? "PAUSED" : "RUNNING");
        string mapError = _botMapError is null ? string.Empty : GameText.Format("MAP CHANGE FAILED: {0}", _botMapError) + "\n";
        string recording = _recordingStatus is null ? string.Empty : $"{_recordingStatus}  |  F9 {GameText.Get("SNAPSHOT")}\n";
        return $"BOT  |  {map}  |  TICK {CurrentTick}  |  {SimulationSpeeds.Label(Speed)}  |  {state}  |  {GameText.Get("PGUP / PGDN MAP")}\n" +
            mapError +
            recording +
            $"{_botOptions.BotId}  |  {_botOptions.Faction}  |  {_botOptions.Skill}" +
            $"{(_botOptions.ConfigurationId is null ? string.Empty : $"  |  {_botOptions.ConfigurationId}")}" +
            $"  |  SEED {_botOptions.RandomSeed}\n" +
            GameText.Get("CTRL +/- SPEED  |  CTRL HOME 1x  |  SPACE PAUSE  |  . STEP WHEN PAUSED  |  R RESTART") + "  |  " +
            GameText.Format("4 TOWER PREVIEW {0}  |  ESC SETUP", FormatLayer(PlacementPlannerDebugLayer.Towers)) + "\n" +
            mouse;
    }

    /// <summary>Creates a recorder for a new bot match when recording is enabled.</summary>
    /// <param name="mapName">The map of the new match, used in the directory name.</param>
    /// <returns>The recorder writing into a new subdirectory, or <see langword="null"/>.</returns>
    private MatchRecorder? CreateRecorder(string mapName)
    {
        if (_recordDirectory is null)
        {
            return null;
        }

        string directory = Path.Combine(_recordDirectory,
            $"{mapName}-seed{_botOptions.RandomSeed}-{DateTime.Now:yyyyMMdd-HHmmss}");
        return new MatchRecorder(new MatchRecorderOptions
        {
            OutputDirectory = directory,
            Revision = RecordingRevision.TryDetect(),
        });
    }

    /// <summary>Finishes the recording of the current match, if one is running.</summary>
    private void CompleteRecording()
    {
        if (_recorder is not null && _match is not null)
        {
            _recorder.Complete(_match);
        }

        _recorder?.Dispose();
        _recorder = null;
        _recordingStatus = null;
    }

    /// <summary>Formats whether one placement-diagnostic layer is visible.</summary>
    /// <param name="layer">The layer to describe.</param>
    /// <returns>ON or OFF.</returns>
    private string FormatLayer(PlacementPlannerDebugLayer layer) =>
        _placementPlannerDebug.VisibleLayers.Contains(layer) ? GameText.Get("ON") : GameText.Get("OFF");
}
