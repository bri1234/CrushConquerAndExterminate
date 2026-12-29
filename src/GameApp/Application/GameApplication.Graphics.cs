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
    private bool _testOnStartup;
    private GraphicsBenchmarkScene? _testScene;
    private GraphicsBenchmark _test = new();
    private Point _testSize;
    private bool _sampleNextFrame;
    private TimeSpan _updateTime;
    private GraphicsPerformanceMonitor _graphicsPerformance = new();

    private bool CanMonitorGraphics => IsActive && _navigation.Current == ApplicationScreen.MultiplayerGame &&
        _settings.ShowGraphicsAdvice && _settings.GraphicsQuality != GraphicsQuality.Low &&
        _multiplayer.Session is { IsMatchPaused: false, State: not null } && _match.CanMeasureGraphics;

    private bool ShowsAdvice => _graphicsPerformance.Visible && CanMonitorGraphics && !_match.IsMapDragging;

    private GraphicsQuality LowerQuality => _settings.GraphicsQuality == GraphicsQuality.High
        ? GraphicsQuality.Medium : GraphicsQuality.Low;

    /// <summary>Opens a standalone scene without touching the current selection or simulation.</summary>
    private void StartGraphicsTest()
    {
        _testOnStartup = false;
        try
        {
            _test = new GraphicsBenchmark();
            _testScene = new GraphicsBenchmarkScene(GraphicsDevice);
            _testSize = GraphicsDevice.Viewport.Bounds.Size;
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
            Point size = GraphicsDevice.Viewport.Bounds.Size;
            if (!IsActive || size.X <= 0 || size.Y <= 0)
            {
                _sampleNextFrame = false;
                return;
            }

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

            _testScene!.Draw(batch, _test);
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
