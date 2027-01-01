using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Application;

/// <summary>Renders the world at a fraction of the window size before the native interface pass.</summary>
internal sealed class WorldRenderTarget : IDisposable
{
    private RenderTarget2D? _target;

    /// <summary>Rounds each dimension independently and keeps tiny windows drawable.</summary>
    internal static Point Size(Point window, float scale) => new(
        Math.Max(1, (int)MathF.Round(window.X * scale)),
        Math.Max(1, (int)MathF.Round(window.Y * scale)));

    /// <summary>Reuses the depth-enabled world buffer. Native resolution draws directly to the window.</summary>
    internal void Begin(GraphicsDevice device, float scale)
    {
        if (scale == 1f)
        {
            ReleaseTarget();
            return;
        }

        Point size = Size(device.Viewport.Bounds.Size, scale);
        if (_target?.Width != size.X || _target.Height != size.Y)
        {
            ReleaseTarget();
            _target = new RenderTarget2D(device, size.X, size.Y, false, SurfaceFormat.Color, DepthFormat.Depth24);
        }

        device.SetRenderTarget(_target);
        device.Clear(IndustrialPalette.Background);
    }

    /// <summary>Upscales the completed scene once and restores the window for all UI drawing.</summary>
    internal void End(SpriteBatch batch)
    {
        if (_target is null) return;

        GraphicsDevice device = batch.GraphicsDevice;
        device.SetRenderTarget(null);
        batch.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.LinearClamp);
        batch.Draw(_target, device.Viewport.Bounds, Color.White);
        batch.End();
    }

    /// <summary>Releases the buffer when resizing or leaving scaled rendering.</summary>
    private void ReleaseTarget()
    {
        _target?.Dispose();
        _target = null;
    }

    /// <summary>Releases the world buffer when the renderer is unloaded.</summary>
    public void Dispose() => ReleaseTarget();
}
