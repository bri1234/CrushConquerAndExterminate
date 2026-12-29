using GameToolsUi;
using Microsoft.Xna.Framework;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Hosts the economy dashboard and keeps its window responsive during searches and simulations.</summary>
internal sealed class OptimizationGuiApplication : Microsoft.Xna.Framework.Game
{
    private readonly GraphicsDeviceManager _graphics;
    private readonly OptimizationDashboard _dashboard;
    private ImGuiRenderer? _renderer;
    private bool _closeRequested;

    /// <summary>Creates a resizable window with a modest frame-rate limit.</summary>
    public OptimizationGuiApplication()
    {
        _dashboard = new();
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1400,
            PreferredBackBufferHeight = 900,
            SynchronizeWithVerticalRetrace = true,
        };
        Window.Title = "Crush, Conquer and Exterminate - Build-Order Optimization";
        Window.AllowUserResizing = true;
        IsMouseVisible = true;
        TargetElapsedTime = TimeSpan.FromSeconds(1.0 / 30);
        Exiting += OnWindowExiting;
    }

    /// <summary>Creates the shared ImGui renderer after the graphics device exists.</summary>
    protected override void LoadContent() => _renderer = new ImGuiRenderer(this);

    /// <summary>Refreshes background work and finishes a deferred close after it has stopped.</summary>
    protected override void Update(GameTime gameTime)
    {
        _dashboard.Update(gameTime.TotalGameTime);
        if (_closeRequested && !_dashboard.IsBusy)
        {
            Exit();
        }

        base.Update(gameTime);
    }

    /// <summary>Renders the dashboard.</summary>
    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(new Color(24, 26, 31));
        _renderer!.BeginLayout(gameTime);
        _dashboard.Draw(_closeRequested);
        _renderer.EndLayout();
        base.Draw(gameTime);
    }

    /// <summary>Defers window closure until the active search or simulation has stopped.</summary>
    private void OnWindowExiting(object? sender, ExitingEventArgs args)
    {
        if (!_dashboard.IsBusy)
        {
            return;
        }

        args.Cancel = true;
        _closeRequested = true;
        _dashboard.Stop();
    }

    /// <summary>Releases the renderer and awaits any remaining work before shutdown.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Exiting -= OnWindowExiting;
            _dashboard.Dispose();
            _renderer?.Dispose();
        }
        base.Dispose(disposing);
    }
}
