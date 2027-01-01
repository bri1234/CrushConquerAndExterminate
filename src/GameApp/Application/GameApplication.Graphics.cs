using GameApp.UI;
using GameCoreLib.Render;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GameApp.Application;

/// <summary>Coordinates the startup test, settings preview and optional in-match advice.</summary>
public sealed partial class GameApplication
{
    private int _activeFrameRateLimit = GameSettings.DefaultFrameRateLimit;
    private bool _testOnStartup;
    private GraphicsBenchmarkScene? _testScene;
    private GraphicsBenchmark _test = new();
    private Point _testSize;
    private float _testScale;
    private bool _sampleNextFrame;
    private TimeSpan _updateTime;
    private GraphicsPerformanceMonitor _graphicsPerformance = new();

    private bool CanMonitorGraphics => IsActive && _navigation.Current == ApplicationScreen.MultiplayerGame &&
        _settings.FrameRateLimit != 30 && _settings.ShowGraphicsAdvice &&
        _settings.GraphicsQuality != GraphicsQuality.Low &&
        _multiplayer.Session is { IsMatchPaused: false, State: not null } && _match.CanMeasureGraphics;

    private bool ShowsAdvice => _graphicsPerformance.Visible && CanMonitorGraphics && !_match.IsMapDragging;

    private GraphicsQuality LowerQuality => _settings.GraphicsQuality == GraphicsQuality.High
        ? GraphicsQuality.Medium : GraphicsQuality.Low;

    /// <summary>Changes the game loop between update batches so a settings click cannot alter a pending tick.</summary>
    protected override bool BeginDraw()
    {
        int limit = _testScene is null ? _settings.FrameRateLimit : 60;
        if (_activeFrameRateLimit != limit)
        {
            // A 45 FPS limit needs a cadence independent of a 60 Hz monitor.
            bool sync = limit is 30 or 60;
            if (_graphics.SynchronizeWithVerticalRetrace != sync)
            {
                _graphics.PreferredBackBufferWidth = GraphicsDevice.PresentationParameters.BackBufferWidth;
                _graphics.PreferredBackBufferHeight = GraphicsDevice.PresentationParameters.BackBufferHeight;
                _graphics.SynchronizeWithVerticalRetrace = sync;
                _graphics.ApplyChanges();
            }

            IsFixedTimeStep = limit != 0;
            int target = limit == 0 ? GameSettings.DefaultFrameRateLimit : limit;
            TargetElapsedTime = TimeSpan.FromTicks((long)Math.Round((double)TimeSpan.TicksPerSecond / target));
            _activeFrameRateLimit = limit;
        }

        return base.BeginDraw();
    }

    /// <summary>Opens a standalone scene without touching the current selection or simulation.</summary>
    private void StartGraphicsTest()
    {
        _testOnStartup = false;
        try
        {
            _test = new GraphicsBenchmark();
            _testScene = new GraphicsBenchmarkScene(GraphicsDevice);
            _testScale = _navigation.Current == ApplicationScreen.Settings
                ? _settingsScreen.SelectedRenderScale : _settings.RenderScale;
            _testSize = WorldRenderTarget.Size(GraphicsDevice.Viewport.Bounds.Size, _testScale);
            _sampleNextFrame = false;
            UiPointer.Hand = false;
            UiPointer.Apply();
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogWarning(exception, "Could not start graphics test");
            EndGraphicsTest("Graphics test unavailable");
        }
    }

    /// <summary>Excludes inactive frames and repeats all passes if the resolution changes.</summary>
    private void DrawGraphicsTest(SpriteBatch batch, SpriteFont font, TimeSpan interval)
    {
        try
        {
            Point window = GraphicsDevice.Viewport.Bounds.Size;
            if (!IsActive || window.X <= 0 || window.Y <= 0)
            {
                _sampleNextFrame = false;
                return;
            }

            Point size = WorldRenderTarget.Size(window, _testScale);
            if (_testSize != size)
            {
                _testSize = size;
                _test = new GraphicsBenchmark();
                _sampleNextFrame = false;
            }

            if (_sampleNextFrame) _test.Advance(interval);
            if (_test.Finished)
            {
                _logger.LogInformation("Graphics test at {Width}x{Height}: {Low:F1}/{Medium:F1}/{High:F1} FPS, selected {Quality}",
                    size.X, size.Y, _test.FramesPerSecond[0], _test.FramesPerSecond[1], _test.FramesPerSecond[2],
                    _test.Recommendation);
                EndGraphicsTest(GameText.Format("Automatic graphics quality: {0}", GameText.Get(_test.Recommendation.ToString())));
                return;
            }

            _testScene!.Draw(batch, _test, _testScale);
            GraphicsPerformanceOverlay.DrawTest(batch, font, Metrics, _test, Mouse.GetState().Position);
            UiPointer.Apply();
            _sampleNextFrame = true;
        }
        catch (Exception exception) when (RuntimeFailurePolicy.IsRecoverable(exception))
        {
            _logger.LogWarning(exception, "Graphics test failed");
            RecoverSpriteBatchAfterDrawFailure(batch);
            EndGraphicsTest("Graphics test unavailable");
        }
    }

    /// <summary>Applies only completed startup results. A manual test stays pending until Apply.</summary>
    private void EndGraphicsTest(string status)
    {
        _testScene?.Dispose();
        _testScene = null;
        if (_navigation.Current == ApplicationScreen.Settings)
        {
            if (_test.Finished) _settingsScreen.PreviewRecommendation(_test.Recommendation);
            else _settingsScreen.SetStatus(status);
            return;
        }

        _mainMenu.SetStatus(status);
        if (_test.Finished)
        {
            _settings.RecommendedGraphicsQuality = _test.Recommendation;
            _settings.GraphicsQuality = _test.Recommendation;
            SaveGraphicsSettings();
        }
    }

    /// <summary>Consumes the notice click without issuing an order to the map underneath.</summary>
    private void RespondToAdvice(Point mouse)
    {
        UiMetrics metrics = Metrics.FitMenu();
        foreach (var action in Enum.GetValues<GraphicsAdviceAction>())
        {
            if (!GraphicsPerformanceOverlay.Button(metrics, action).Contains(mouse)) continue;

            _graphicsPerformance.Dismiss();
            if (action == GraphicsAdviceAction.Decline) return;

            if (action == GraphicsAdviceAction.Never)
            {
                _settings.ShowGraphicsAdvice = false;
            }
            else
            {
                _settings.GraphicsQuality = LowerQuality;
                _settings.AutomaticGraphicsQuality = false;
            }

            SaveGraphicsSettings();
            return;
        }
    }

    /// <summary>Keeps the local preference active if writing the settings file fails.</summary>
    private void SaveGraphicsSettings()
    {
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Could not save graphics settings");
            string message = GameText.Format("Could not save settings: {0}", exception.Message);
            if (_navigation.Current == ApplicationScreen.MainMenu) _mainMenu.SetStatus(message);
            else _match.SetSaveStatus(message);
        }
    }
}
