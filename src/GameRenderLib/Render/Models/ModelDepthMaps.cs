using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Maintains camera depth for ambient occlusion and light depth for self-shadowing on High.</summary>
internal sealed class ModelDepthMaps(GraphicsDevice device, Effect effect) : IDisposable
{
    private RenderTarget2D? _camera;
    private RenderTarget2D? _light;

    /// <summary>Renders both projections before the terrain. Preserve viewport and scissor across target switches.</summary>
    internal void Render(Matrix camera, float zoom, Color background, Action<bool> draw)
    {
        Viewport viewport = device.Viewport;
        Rectangle scissor = device.ScissorRectangle;
        RenderTargetBinding[] previous = device.GetRenderTargets();
        int width = viewport.Width;
        int height = viewport.Height;
        EnsureTargets(width, height);

        // Project along the key light (-6,13,6) onto the map. The margin includes elevated geometry.
        float spanX = width / zoom + 384;
        float spanZ = height / zoom / ModelAlignment.SinElevation + 384;
        Matrix light = new(
            2 / spanX, 0, 0, 0,
            12 / (13 * spanX), 12 / (13 * spanZ), -1f / 2048, 0,
            0, -2 / spanZ, 0, 0,
            0, 0, 0.5f, 1);

        try
        {
            effect.CurrentTechnique = effect.Techniques["Depth"];
            device.RasterizerState = RasterizerState.CullNone;
            device.DepthStencilState = DepthStencilState.Default;
            device.BlendState = BlendState.Opaque;
            DrawDepth(_light!, light, true, draw);
            DrawDepth(_camera!, camera, false, draw);
        }
        finally
        {
            device.SetRenderTargets(previous);
            device.Viewport = viewport;
            device.ScissorRectangle = scissor;
            if (previous.Length == 0 || previous[0].RenderTarget is RenderTarget2D { RenderTargetUsage: RenderTargetUsage.DiscardContents })
            {
                device.Clear(background);
            }
        }

        effect.Parameters["LightProjection"].SetValue(light);
        effect.Parameters["LightDepth"].SetValue(_light);
        effect.Parameters["CameraDepth"].SetValue(_camera);
        effect.Parameters["DepthMetrics"].SetValue(new Vector4(1f / width, 1f / height, 1 / zoom,
            4 * height / zoom + 2047));
        effect.Parameters["ShadowMetrics"].SetValue(new Vector3(1f / _light!.Width, 1f / _light.Height,
            Math.Max(spanX / _light.Width, spanZ / _light.Height)));
    }

    /// <summary>Stores orthographic depth in a single floating-point color channel.</summary>
    private void DrawDepth(RenderTarget2D target, Matrix projection, bool keepInstances, Action<bool> draw)
    {
        device.SetRenderTarget(target);
        device.Clear(Color.White);
        effect.Parameters["DepthProjection"].SetValue(projection);
        draw(keepInstances);
    }

    /// <summary>Bounds allocation on large desktops and reuses both targets until resize.</summary>
    private void EnsureTargets(int width, int height)
    {
        if (_camera?.Width == width && _camera.Height == height && _light is not null)
        {
            return;
        }

        ReleaseTargets();
        _camera = new RenderTarget2D(device, width, height, false, SurfaceFormat.Single, DepthFormat.Depth24);
        _light = new RenderTarget2D(device, Math.Min(4096, width * 2), Math.Min(4096, height * 3),
            false, SurfaceFormat.Single, DepthFormat.Depth24);
    }

    /// <summary>Releases both targets when leaving High or unloading a map.</summary>
    public void Dispose() => ReleaseTargets();

    /// <summary>Removes references to targets before resizing or changing quality.</summary>
    private void ReleaseTargets()
    {
        effect.Parameters["LightDepth"].SetValue((Texture2D?)null);
        effect.Parameters["CameraDepth"].SetValue((Texture2D?)null);
        _camera?.Dispose();
        _light?.Dispose();
        _camera = null;
        _light = null;
    }
}
