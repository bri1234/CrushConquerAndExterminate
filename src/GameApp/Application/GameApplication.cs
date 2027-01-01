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

using System.Diagnostics;
using GameApp.Application.Screens;
using GameApp.Assets;
using GameApp.Audio;
using GameApp.Diagnostics;
using GameCoreLib.Helper;
using GameApp.GameScreen;
using GameApp.Multiplayer;
using GameApp.Networking;
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Extensions.Logging;

namespace GameApp.Application;

/// <summary>
/// Hosts the main game window and draws the initial menu.
/// </summary>
public sealed partial class GameApplication
    : Microsoft.Xna.Framework.Game,
        IApplicationShell,
        ISettingsScreenHost,
        IMultiplayerFlowHost,
        IMatchScreenHost,
        IApplicationRecoveryHost
{

    private readonly GraphicsDeviceManager _graphics;
    private readonly bool _startDebugMultiplayer;
    private readonly TestArenaMode _testArenaMode;
    private readonly ILogger<GameApplication> _logger;
    private readonly GameAudioController _audio;
    private SpriteBatch? _spriteBatch;
    private SpriteFont? _font;
    private readonly MultiplayerFlowController _multiplayer;
    private readonly MatchScreenController _match;
    private readonly TestArenaScreen _testArena;
    private readonly BotArenaSetupScreen _botArenaSetup;
    private readonly MainMenuScreen _mainMenu;
    private readonly CreditsScreen _credits;
    private readonly LoadGameScreen _loadGame;
    private readonly ResumeLobbyScreen _resumeLobby;
    private readonly IReadOnlyDictionary<ApplicationScreen, IApplicationScreen> _screens;
    private readonly GameSettingsStore _settingsStore;
    private readonly GameAssetLoader _assets;
    private readonly SettingsScreenController _settingsScreen;
    private readonly GameSettings _settings;
    private readonly GameDiagnosticsService _diagnostics;
    private readonly TextInputController _textInput;
    private readonly ApplicationInput _input = new();
    private readonly GameAssetLoadingController _loading;
    private readonly ApplicationExitController _exit;
    private readonly ScreenNavigator _navigation;
    private readonly FramePerformanceMonitor _framePerformanceMonitor = new();
    private MapDragMode _mapDragMode;
    private MinimapSize _minimapSize;
    private readonly ApplicationRecoveryController _recovery;
    private float _displayScale = 1f;

    /// <summary>
    /// Gets the screen area and interface scale the current frame is laid out against.
    /// </summary>
    /// <remarks>
    /// The window can be resized or moved to another monitor at any time, so both halves are
    /// read per frame rather than stored. This is the one place in the application where they
    /// are produced; every screen below receives them as a single value.
    /// </remarks>
    private UiMetrics Metrics
    {
        get
        {
            var metrics = new UiMetrics(GraphicsDevice.Viewport, _displayScale);
            return _navigation.Current is ApplicationScreen.MultiplayerGame or ApplicationScreen.TestArena
                ? metrics : metrics.FitMenu();
        }
    }

    /// <summary>
    /// Initializes the game window and its default graphics settings.
    /// </summary>
    /// <param name="loggerFactory">The factory used to create component loggers.</param>
    /// <param name="startDebugMultiplayer">
    /// Whether to start a local multiplayer match with one AI immediately after loading.
    /// </param>
    /// <param name="debugMode">Whether to enable debug gameplay features.</param>
    /// <param name="flowFieldsEnabled">Whether hosted matches use group flow fields.</param>
    /// <param name="testArenaMode">The development test-arena scenario to start.</param>
    /// <param name="recordDirectory">The directory that receives bot-arena recordings, if any.</param>
    public GameApplication(
        ILoggerFactory loggerFactory,
        bool startDebugMultiplayer = false,
        bool debugMode = false,
        bool flowFieldsEnabled = true,
        TestArenaMode testArenaMode = TestArenaMode.None,
        string? recordDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _logger = loggerFactory.CreateLogger<GameApplication>();
        _recovery = new ApplicationRecoveryController(this, _logger);
        _diagnostics = new GameDiagnosticsService(loggerFactory.CreateLogger<GameDiagnosticsService>());
        _audio = new GameAudioController(loggerFactory);
        _settingsStore = GameSettingsStore.CreateDefault();
        string? settingsLoadError = null;
        try
        {
            _settings = _settingsStore.Load();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(exception, "Could not load game settings; using defaults");
            _settings = new GameSettings();
            settingsLoadError = GameText.Format("Could not load settings: {0}", exception.Message);
        }

        GameText.Language = _settings.Language;
        _mapDragMode = _settings.MapDragMode;
        _minimapSize = _settings.MinimapSize;
        _logger.LogInformation(
            "Application settings: music volume {MusicVolumePercent}%, sound effects volume {SoundEffectsVolumePercent}%, " +
            "map drag mode {MapDragMode}, minimap size {MinimapSize}",
            _settings.MusicVolumePercent,
            _settings.SoundEffectsVolumePercent,
            _settings.MapDragMode,
            _settings.MinimapSize);

        _textInput = new TextInputController(_logger);
        _multiplayer = new MultiplayerFlowController(
            this,
            loggerFactory,
            _logger,
            debugMode,
            flowFieldsEnabled);
        _assets = new GameAssetLoader(loggerFactory);
        _settingsScreen = new SettingsScreenController(
            this,
            _settings,
            _settingsStore,
            _logger,
            () => _diagnostics.Status);
        _settingsScreen.GraphicsTestRequested += StartGraphicsTest;
        _testOnStartup = settingsLoadError is null && _settings.AutomaticGraphicsQuality &&
            _settings.RecommendedGraphicsQuality is null && testArenaMode == TestArenaMode.None && !startDebugMultiplayer;
        if (settingsLoadError is not null)
        {
            _settingsScreen.SetStatus(settingsLoadError);
        }

        _match = new MatchScreenController(this);
        _testArena = new TestArenaScreen(recordDirectory);
        _botArenaSetup = new BotArenaSetupScreen(StartBotArena, ReturnToMainMenu);
        _multiplayer.ConfigureAutosave(
            () => _settings.AutosaveIntervalMinutes,
            _match.SetSaveStatus);
        _mainMenu = new MainMenuScreen(this, _multiplayer);
        _credits = new CreditsScreen(this);
        _loadGame = new LoadGameScreen(this, _multiplayer, _mainMenu, _logger);
        _loading = new GameAssetLoadingController(_assets, _mainMenu, _settingsScreen, _match,
            _audio, _botArenaSetup, _logger);
        _assets.Replaced += _loading.OnGameAssetsReplaced;
        _navigation = new ScreenNavigator(_settingsScreen, _match, _multiplayer, _testArena,
            _botArenaSetup, testArenaMode, _mainMenu, _recovery);
        _exit = new ApplicationExitController(_navigation, _multiplayer, _match, _mainMenu, Exit);

        _resumeLobby = new ResumeLobbyScreen(this, _multiplayer, _mainMenu);

        // Keyed by what each screen says it is, rather than by a key written beside it: the two
        // could disagree, and nothing would notice. This way a screen registered twice fails
        // here instead of quietly shadowing the other one.
        _screens = new IApplicationScreen[]
        {
            _mainMenu,
            new SettingsScreen(_settingsScreen, _mainMenu, _match),
            _credits,
            _loadGame,
            _resumeLobby,
            new MultiplayerSetupScreen(_multiplayer),
            new MultiplayerJoinScreen(_multiplayer),
            new MultiplayerLobbyScreen(_multiplayer),
            _match,
            _botArenaSetup,
            _testArena,
        }.ToDictionary(screen => screen.Id);

        _testArenaMode = testArenaMode;
        _startDebugMultiplayer = testArenaMode == TestArenaMode.None && startDebugMultiplayer;
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredDepthStencilFormat = DepthFormat.Depth24,
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720,
        };

        Content.RootDirectory = "Content";
        Window.Title = "Crush, Conquer and Exterminate";
        Window.AllowUserResizing = true;
        Window.AllowAltF4 = false;
        Window.TextInput += OnTextInput;
        Exiting += _exit.OnGameExiting;
        IsMouseVisible = true;
    }

    /// <summary>
    /// Loads the font, sprite batch, and menu graphics.
    /// </summary>
    protected override void LoadContent()
    {
        LogMonoGameStartupReport();
        _spriteBatch = new SpriteBatch(GraphicsDevice);

        // The font is the one piece with no substitute: without it not even a failure can be
        // put on screen. Everything after it is loaded so that one broken screen does not stop
        // the others from working.
        _font = Content.Load<SpriteFont>("DefaultFont");
        LoadScreenContent("main menu", () => _mainMenu.LoadContent(GraphicsDevice, Content));
        LoadScreenContent("credits", () => _credits.LoadContent(GraphicsDevice, Content));
        LoadScreenContent("load game", () => _loadGame.LoadContent(GraphicsDevice));
        LoadScreenContent("resume lobby", () => _resumeLobby.LoadContent(GraphicsDevice));
        LoadScreenContent("settings", () => _settingsScreen.LoadContent(GraphicsDevice));
        LoadScreenContent("multiplayer", () => _multiplayer.LoadContent(GraphicsDevice, Content, _settings));
        LoadScreenContent("match", () => _match.LoadContent(GraphicsDevice, Content, _settings));
        LoadScreenContent("test arena", () => _testArena.LoadContent(GraphicsDevice, Content, _settings));
        LoadScreenContent("bot arena setup", () => _botArenaSetup.LoadContent(GraphicsDevice));
        LoadScreenContent("music", () => _audio.LoadMusic(Content, _settings.MusicVolumePercent));
        LoadScreenContent("sound effects", () => _audio.LoadSoundEffects(_settings.SoundEffectsVolumePercent));
        _loading.BeginLoadingConfiguredGameAssets();

        if (_testArenaMode != TestArenaMode.None)
        {
            if (_testArenaMode == TestArenaMode.Bot)
            {
                _navigation.Navigate(ApplicationScreen.BotArenaSetup);
            }
            else
            {
                StartTestArena();
            }
        }
        else if (_startDebugMultiplayer)
        {
            StartDebugMatch();
        }
    }

    /// <summary>
    /// Loads one content group and keeps the application alive when it fails.
    /// </summary>
    /// <param name="description">The content group named in the failure message.</param>
    /// <param name="load">The load operation.</param>
    private void LoadScreenContent(string description, Action load)
    {
        try
        {
            load();
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogError(exception, "Could not load the {Description} content", description);
            _mainMenu.SetStatus($"The {description} graphics could not be loaded");
        }
    }

    /// <summary>
    /// Starts the immediate debug match requested on the command line.
    /// </summary>
    private void StartDebugMatch()
    {
        try
        {
            _multiplayer.StartDebugMatch();
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogError(exception, "Could not start the debug match");
            _navigation.Navigate(ApplicationScreen.MainMenu);
            _mainMenu.SetStatus(RuntimeFailurePolicy.Describe(exception));
        }
    }

    /// <summary>Loads the multiplayer maps and opens the requested local test scenario.</summary>
    private void StartTestArena(BotArenaOptions? options = null)
    {
        try
        {
            _loading.CompleteGameAssetLoading(GraphicsDevice, waitForCompletion: true);
            GameAssetSet assets = _assets.Current
                ?? throw new InvalidOperationException(
                    "Game data could not be loaded.");
            _testArena.Enter(
                _testArenaMode,
                assets.CreateMultiplayerMaps(GraphicsDevice),
                assets,
                Metrics,
                options);
            _navigation.Navigate(ApplicationScreen.TestArena);
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogError(exception, "Could not start the test arena");
            _navigation.HandleArenaFailure(RuntimeFailurePolicy.Describe(exception));
        }
    }

    /// <summary>Starts a bot match with the settings confirmed on the preparation screen.</summary>
    private void StartBotArena(BotArenaOptions options) => StartTestArena(options);

    /// <summary>
    /// Writes the initialized MonoGame graphics environment to the application log.
    /// </summary>
    private void LogMonoGameStartupReport()
    {
        GraphicsAdapter adapter = GraphicsDevice.Adapter;
        DisplayMode displayMode = adapter.CurrentDisplayMode;
        PresentationParameters presentation = GraphicsDevice.PresentationParameters;
        string monoGameVersion = typeof(Microsoft.Xna.Framework.Game)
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
    /// Processes menu input for the current frame.
    /// </summary>
    /// <param name="gameTime">Timing information for the current frame.</param>
    protected override void Update(GameTime gameTime)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            UpdateFrame(gameTime);
            UpdateDiagnostics();
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _recovery.HandleUpdateFailure(exception);
            _input.CaptureCurrentInputState();
            base.Update(gameTime);
        }
        finally
        {
            _updateTime += Stopwatch.GetElapsedTime(start);
        }
    }

    /// <summary>Services local HTTP reads after the active match or bot arena has completed its frame.</summary>
    private void UpdateDiagnostics()
    {
        var session = _multiplayer.Session;
        bool arena = _testArena.SimulationState is not null;
        _diagnostics.Update(_settings.HttpDiagnosticsEnabled,
            arena ? _testArena.SimulationState : session?.State,
            arena ? TestArenaScreen.BotPlayerId : session?.LocalPlayerId ?? 0,
            arena || (session?.IsHost ?? false),
            arena ? _testArena.IsPaused : session?.IsMatchPaused ?? false);
    }

    /// <summary>
    /// Processes application, networking, and input updates for one frame.
    /// </summary>
    /// <param name="gameTime">Timing information for the current frame.</param>
    private void UpdateFrame(GameTime gameTime)
    {
        if (_recovery.IsMinimalPresentation)
        {
            // Nothing before this line is safe any more, asset completion and audio included:
            // the plain presentation exists because the regular frame kept failing.
            UpdateStoppedFrame(gameTime);
            return;
        }

        _loading.CompleteGameAssetLoading(GraphicsDevice, waitForCompletion: false);
        _loading.UpdateAssetLoadingProgress();
        _audio.UpdateMusic(_navigation.Current, _settingsScreen.ReturnScreen);
        _displayScale = DisplayScaleProvider.GetScale(Window);
        if (_recovery.IsMatchUpdateSuppressed)
        {
            // Once the match is suppressed, the only interaction still owed to the player is the
            // one that gets them out. Running the regular screen update would keep calling into
            // the code that just failed and turn its next failure into a second report.
            UpdateStoppedFrame(gameTime);
            return;
        }

        _multiplayer.Update(gameTime.ElapsedGameTime);
        if (!_match.HasRuntimeError)
        {
            _audio.UpdateGameplaySoundEffects(_multiplayer.Session, _match, Metrics);
        }

        _navigation.UpdateSession(TryEnterMultiplayerGame);

        KeyboardState keyboardState = Keyboard.GetState();
        var keyboard = _input.KeysSinceLastFrame(keyboardState);
        GamePadState gamePadState = GamePad.GetState(PlayerIndex.One);
        bool escapePressed = keyboard.IsNewPress(Keys.Escape);
        bool gamePadBackPressed = _input.BackPressed(gamePadState);
        if (_navigation.Current != ApplicationScreen.MainMenu) _testOnStartup = false;
        if (_testOnStartup && IsActive && _assets.Current is not null) StartGraphicsTest();

        if (_testScene is not null)
        {
            MouseState testMouse = Mouse.GetState();
            if (escapePressed || gamePadBackPressed || (IsActive && _input.LeftClicked(testMouse) &&
                GraphicsPerformanceOverlay.CancelButton(Metrics).Contains(testMouse.Position)))
            {
                EndGraphicsTest("Graphics test cancelled");
            }

            _input.Remember(testMouse, keyboardState, gamePadState);
            base.Update(gameTime);
            return;
        }

        ProcessTextNavigation(keyboard);

        if (escapePressed || gamePadBackPressed)
        {
            if (_navigation.Current != ApplicationScreen.MainMenu || !_mainMenu.CloseControls())
            {
                _navigation.ProcessBackAction(_exit.RequestApplicationExit);
            }
        }

        MouseState mouseState = Mouse.GetState();
        bool mouseClicked = _input.LeftClicked(mouseState);
        bool rightMouseClicked = _input.RightClicked(mouseState);
        bool overAdvice = ShowsAdvice && GraphicsPerformanceOverlay.Panel(Metrics.FitMenu()).Contains(mouseState.Position);
        if (overAdvice && mouseClicked) RespondToAdvice(mouseState.Position);

        if (IsActive && !overAdvice && (mouseClicked || rightMouseClicked) &&
            _screens.TryGetValue(_navigation.Current, out IApplicationScreen? clickedScreen))
        {
            if (mouseClicked)
            {
                clickedScreen.ProcessLeftClick(
                    mouseState.Position,
                    Metrics);
            }

            if (rightMouseClicked)
            {
                clickedScreen.ProcessRightClick(
                    mouseState.Position,
                    Metrics);
            }
        }

        if (_navigation.Current == ApplicationScreen.Settings)
        {
            _settingsScreen.UpdateSlider(mouseState.X, IsActive && mouseState.LeftButton == ButtonState.Pressed, Metrics);
        }

        _match.Update(
            mouseState,
            _input.PreviousMouse,
            keyboard,
            IsActive && !overAdvice && _navigation.Current == ApplicationScreen.MultiplayerGame,
            Metrics,
            gameTime.ElapsedGameTime);
        _testArena.Update(
            mouseState,
            _input.PreviousMouse,
            keyboard,
            IsActive && _navigation.Current == ApplicationScreen.TestArena,
            _mapDragMode,
            Metrics,
            gameTime.ElapsedGameTime);
        IsMouseVisible = overAdvice || _navigation.Current != ApplicationScreen.MultiplayerGame || _match.IsMouseVisible;

        _input.Remember(mouseState, keyboardState, gamePadState);

        base.Update(gameTime);
    }

    /// <summary>
    /// Processes the reduced input of a frame whose regular update was stopped.
    /// </summary>
    /// <param name="gameTime">Timing information for the current frame.</param>
    /// <remarks>
    /// Only two things happen here: the player may leave, and the error dialog may be clicked.
    /// Both paths are short and touch no simulation, which is what makes them usable after the
    /// simulation or the interface has already failed once.
    /// </remarks>
    private void UpdateStoppedFrame(GameTime gameTime)
    {
        KeyboardState keyboardState = Keyboard.GetState();
        MouseState mouseState = Mouse.GetState();
        var keyboard = _input.KeysSinceLastFrame(keyboardState);
        bool escapePressed = keyboard.IsNewPress(Keys.Escape);
        bool mouseClicked = _input.LeftClicked(mouseState);

        if (_recovery.IsMinimalPresentation)
        {
            if (escapePressed)
            {
                _exit.RequestApplicationExit();
            }
        }
        else if (escapePressed)
        {
            ReturnToMainMenu();
        }
        else if (IsActive && mouseClicked)
        {
            _match.ProcessLeftClick(mouseState.Position, Metrics);
        }

        IsMouseVisible = true;
        _input.Remember(mouseState, keyboardState, GamePad.GetState(PlayerIndex.One));
        base.Update(gameTime);
    }

    /// <summary>
    /// Draws the menu and current status text.
    /// </summary>
    /// <param name="gameTime">Timing information for the current frame.</param>
    protected override void Draw(GameTime gameTime)
    {
        TimeSpan interval = _framePerformanceMonitor.BeginDraw();
        if (CanMonitorGraphics) _graphicsPerformance.Record(interval, _updateTime);
        else _graphicsPerformance.Interrupt();
        _updateTime = TimeSpan.Zero;
        try
        {
            GraphicsDevice.Clear(IndustrialPalette.Background);

            if (_spriteBatch is null || _font is null)
            {
                return;
            }

            if (_recovery.IsMinimalPresentation)
            {
                DrawMinimalPresentation(_spriteBatch, _font);
            }
            else if (_testScene is not null)
            {
                DrawGraphicsTest(_spriteBatch, _font, interval);
            }
            else if (_screens.TryGetValue(_navigation.Current, out IApplicationScreen? activeScreen))
            {
                DrawActiveScreen(activeScreen, _spriteBatch, _font);
            }

            base.Draw(gameTime);
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _recovery.HandlePresentationFailure(exception);
        }
        finally
        {
            _framePerformanceMonitor.EndDraw(interval);
        }
    }

    /// <summary>
    /// Draws one screen and absorbs a renderer failure.
    /// </summary>
    /// <param name="activeScreen">The screen to draw.</param>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    private void DrawActiveScreen(
        IApplicationScreen activeScreen,
        SpriteBatch spriteBatch,
        SpriteFont font)
    {
        try
        {
            UiPointer.Hand = false;
            activeScreen.Draw(
                spriteBatch,
                font,
                Mouse.GetState().Position,
                Metrics);
            if (ShowsAdvice)
            {
                GraphicsPerformanceOverlay.DrawAdvice(spriteBatch, font, Metrics.FitMenu(), Mouse.GetState().Position,
                    LowerQuality);
            }
            UiPointer.Apply();
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _recovery.HandleScreenDrawFailure(
                exception,
                () => RecoverSpriteBatchAfterDrawFailure(spriteBatch));
        }
    }

    /// <summary>
    /// Draws the last-resort presentation used when the regular interface cannot be drawn.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <remarks>
    /// This draws text on a cleared background and touches no texture, layout, or measurement
    /// helper, because any of those may be what failed. As long as the window still accepts
    /// keys, the player can read the cause and leave the game in an orderly way.
    /// </remarks>
    private void DrawMinimalPresentation(SpriteBatch spriteBatch, SpriteFont font)
    {
        try
        {
            spriteBatch.Begin();
            spriteBatch.DrawString(
                font,
                GameText.Get("The game hit an error it could not recover from."),
                new Vector2(40f, 40f),
                Color.White);
            spriteBatch.DrawString(
                font,
                _recovery.MinimalPresentationMessage ?? string.Empty,
                new Vector2(40f, 70f),
                Color.White);
            spriteBatch.DrawString(
                font,
                GameText.Get("Press Escape to close the game. The log file holds the details."),
                new Vector2(40f, 110f),
                Color.White);
            spriteBatch.End();
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            // Nothing is left to fall back to. The cleared background stays on screen and the
            // window keeps handling input, which is all this frame still owes the player.
            _logger.LogError(exception, "The minimal error presentation could not be drawn");
        }
    }

    /// <summary>
    /// Ends a possibly open sprite batch after a renderer failed between Begin and End.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used by the failed renderer.</param>
    private void RecoverSpriteBatchAfterDrawFailure(SpriteBatch spriteBatch)
    {
        try
        {
            spriteBatch.End();
        }
        catch (InvalidOperationException)
        {
            // The failed renderer had already ended its sprite batch.
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogWarning(exception, "Could not close the sprite batch after a draw failure");
        }

        GraphicsDevice.SetRenderTarget(null);
        GraphicsDevice.ScissorRectangle = GraphicsDevice.Viewport.Bounds;
    }

    /// <summary>
    /// Releases graphics resources owned by the game.
    /// </summary>
    /// <param name="disposing">
    /// <see langword="true"/> to release managed resources; otherwise, <see langword="false"/>.
    /// </param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Window.TextInput -= OnTextInput;
            Exiting -= _exit.OnGameExiting;
            _diagnostics.Dispose();
            _audio.Dispose();
            _match.Dispose();
            _testArena.Dispose();
            _assets.Replaced -= _loading.OnGameAssetsReplaced;
            _assets.Dispose();
            _multiplayer.Dispose();
            _credits.Dispose();
            _loadGame.Dispose();
            _resumeLobby.Dispose();
            _testScene?.Dispose();
            _settingsScreen.Dispose();
            _mainMenu.Dispose();
            _spriteBatch?.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    void IApplicationShell.OpenSettings() => _navigation.OpenSettings();

    /// <inheritdoc />
    void IApplicationShell.Navigate(ApplicationScreen screen) => _navigation.Navigate(screen);

    /// <inheritdoc />
    void IApplicationShell.ReturnToMainMenu() => ReturnToMainMenu();

    /// <inheritdoc />
    void IApplicationShell.OpenLoadGame()
    {
        _loadGame.Open();
        _navigation.Navigate(ApplicationScreen.LoadGame);
    }

    /// <inheritdoc />
    void IApplicationShell.RequestExit() => _exit.RequestApplicationExit();

    /// <inheritdoc />
    bool IApplicationRecoveryHost.IsMatchRunning =>
        _navigation.Current == ApplicationScreen.MultiplayerGame && _multiplayer.Session is not null;

    /// <inheritdoc />
    bool IApplicationRecoveryHost.HasMatchRuntimeError => _match.HasRuntimeError;

    /// <inheritdoc />
    void IApplicationRecoveryHost.ReturnToMainMenu() => ReturnToMainMenu();

    /// <inheritdoc />
    void IApplicationRecoveryHost.SelectMainMenu() => _navigation.Navigate(ApplicationScreen.MainMenu);

    /// <inheritdoc />
    void IApplicationRecoveryHost.SetMainMenuStatus(string message) => _mainMenu.SetStatus(message);

    /// <inheritdoc />
    void IApplicationRecoveryHost.ShowMatchRuntimeError(string message, bool canResume) =>
        _match.ShowRuntimeError(message, canResume);

    /// <inheritdoc />
    void IApplicationRecoveryHost.RequestMatchPause() =>
        _multiplayer.Session?.RequestMatchPause(isPaused: true);

    /// <inheritdoc />
    MultiplayerSession? IMatchScreenHost.Session => _multiplayer.Session;

    /// <inheritdoc />
    MapDragMode IMatchScreenHost.MapDragMode => _mapDragMode;

    /// <inheritdoc />
    MinimapSize IMatchScreenHost.MinimapSize => _minimapSize;

    /// <inheritdoc />
    FramePerformanceMetrics IMatchScreenHost.GetPerformanceMetrics() =>
        _framePerformanceMonitor.GetMetrics(TargetElapsedTime);

    /// <inheritdoc />
    void IMatchScreenHost.ResetPerformanceMetrics() => _framePerformanceMonitor.Reset();

    /// <inheritdoc />
    void IMatchScreenHost.PlayUiSelectionSound() =>
        _audio.PlayUiSelectionSound();

    /// <inheritdoc />
    void IMatchScreenHost.PlayUiRejectionSound() =>
        _audio.PlayUiRejectionSound();

    /// <inheritdoc />
    void IMatchScreenHost.OpenSettings() => _navigation.OpenSettings();

    /// <inheritdoc />
    void IMatchScreenHost.ReturnToMainMenu() => ReturnToMainMenu();

    /// <inheritdoc />
    void IMatchScreenHost.SaveMatch() => _multiplayer.SaveMatch();

    /// <inheritdoc />
    GameAssetSet IMultiplayerFlowHost.PrepareMatchAssets()
    {
        _loading.CompleteGameAssetLoading(GraphicsDevice, waitForCompletion: true);
        GameAssetSet assets = _assets.Current
            ?? throw new InvalidOperationException(
                "Game data could not be loaded.");
        return assets;
    }

    /// <inheritdoc />
    void IMultiplayerFlowHost.ResetMatchState()
    {
        _match.Reset();
    }

    /// <inheritdoc />
    void IMultiplayerFlowHost.Navigate(ApplicationScreen screen) => _navigation.Navigate(screen);

    /// <inheritdoc />
    void IMultiplayerFlowHost.EnterMultiplayerGame() => EnterMultiplayerGame();

    /// <summary>
    /// Enters the match or returns to the main menu if preparation fails.
    /// </summary>
    /// <remarks>
    /// This runs while the lobby is still on screen, in the one moment where the player has
    /// committed to a match and has nothing yet. Map selection, start-position assignment, and
    /// sprite binding all report a missing prerequisite by throwing, so an unusable map or an
    /// incomplete asset set used to end the application exactly here. The main menu displays
    /// the failure after the unusable session has stopped.
    /// </remarks>
    private void TryEnterMultiplayerGame()
    {
        try
        {
            EnterMultiplayerGame();
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogError(exception, "Could not enter the multiplayer match");
            _multiplayer.Stop();
            _navigation.Navigate(ApplicationScreen.MainMenu);
            _mainMenu.SetStatus(RuntimeFailurePolicy.Describe(exception));
        }
    }

    /// <summary>
    /// Selects and prepares the lobby map before showing the multiplayer game screen.
    /// </summary>
    private void EnterMultiplayerGame()
    {
        _recovery.ResetMatchSuppression();
        _graphicsPerformance = new GraphicsPerformanceMonitor();
        _match.Enter(
            _multiplayer.Session ?? throw new InvalidOperationException(
                "The multiplayer game cannot start without an active session."),
            _multiplayer.Maps ?? throw new InvalidOperationException(
                "The multiplayer game cannot start before its maps are loaded."),
            _assets.Current ?? throw new InvalidOperationException(
                "The multiplayer game cannot start before its assets are loaded."),
            _audio,
            Metrics);
        _navigation.Navigate(ApplicationScreen.MultiplayerGame);

        _recovery.OnMatchStarted();
    }


    /// <inheritdoc />
    MapDragMode ISettingsScreenHost.MapDragMode => _mapDragMode;

    /// <inheritdoc />
    MinimapSize ISettingsScreenHost.MinimapSize => _minimapSize;

    /// <inheritdoc />
    void ISettingsScreenHost.PreviewMusicVolume(int volumePercent) =>
        _audio.SetMusicVolume(volumePercent);

    /// <inheritdoc />
    void ISettingsScreenHost.PreviewSoundEffectsVolume(int volumePercent) =>
        _audio.SetSoundEffectsVolume(volumePercent);

    /// <inheritdoc />
    void ISettingsScreenHost.PlayUiSelectionSound() =>
        _audio.PlayUiSelectionSound();

    /// <inheritdoc />
    void ISettingsScreenHost.ApplyMapDragMode(MapDragMode mode) => _mapDragMode = mode;

    /// <inheritdoc />
    void ISettingsScreenHost.ApplyMinimapSize(MinimapSize size) => _minimapSize = size;

    /// <inheritdoc />
    void ISettingsScreenHost.SetMainMenuStatus(string status) => _mainMenu.SetStatus(status);

    /// <inheritdoc />
    void ISettingsScreenHost.CloseSettings(ApplicationScreen returnScreen)
        => _navigation.CloseSettings(returnScreen);

    /// <summary>Handles callbacks registered before the navigator is constructed.</summary>
    private void ReturnToMainMenu() => _navigation.ReturnToMainMenu();

    /// <summary>
    /// Applies typed characters to the focused text input field.
    /// </summary>
    /// <param name="sender">The game window raising the input event.</param>
    /// <param name="eventArgs">The typed character and source key.</param>
    private void OnTextInput(object? sender, TextInputEventArgs eventArgs)
    {
        if (_input.KeysSinceLastFrame(Keyboard.GetState()).IsClipboardModifierDown)
        {
            return;
        }

        if (_navigation.Current == ApplicationScreen.BotArenaSetup)
        {
            _botArenaSetup.ApplyCharacter(eventArgs.Character);
            return;
        }

        if (_navigation.Current is ApplicationScreen.MultiplayerSetup or ApplicationScreen.MultiplayerJoin)
        {
            _multiplayer.ApplyCharacter(eventArgs.Character);
            return;
        }

        if (_navigation.Current == ApplicationScreen.MultiplayerGame)
        {
            _match.ApplyCharacter(eventArgs.Character);
        }
    }

    /// <summary>
    /// Applies clipboard shortcuts and caret navigation to the focused text input field.
    /// </summary>
    /// <param name="keyboard">The keyboard state of the current and previous frame.</param>
    private void ProcessTextNavigation(KeyboardEdge keyboard)
    {
        if (_navigation.Current == ApplicationScreen.BotArenaSetup)
        {
            _botArenaSetup.ProcessTextNavigation(_textInput, keyboard);
            return;
        }

        if (_navigation.Current is ApplicationScreen.MultiplayerSetup or ApplicationScreen.MultiplayerJoin)
        {
            _multiplayer.ProcessTextNavigation(_textInput, keyboard);
            return;
        }

        if (_navigation.Current == ApplicationScreen.MultiplayerGame)
        {
            _match.ProcessTextNavigation(_textInput, keyboard);
        }
    }

}
