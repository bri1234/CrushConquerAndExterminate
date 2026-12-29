using GameCoreLib.Entity;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Groups adjacent model draws by mesh, submitting each rigid part once per group.</summary>
internal sealed class ModelBatch : IDisposable
{
    /// <summary>Per-instance transform, material color and construction plane for Models.fx.</summary>
    internal readonly record struct Instance(Vector4 X, Vector4 Y, Vector4 Z, Color Tint, Vector4 Construction);

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly ModelMuzzleFlashes _flashes;
    private ModelDepthMaps? _depth;
    internal ModelGeometry Geometry { get; }
    private readonly ConstructionSite _site;
    private readonly BlendState _depthOnly = new() { ColorWriteChannels = ColorWriteChannels.None };
    private readonly DepthStencilState _surface = new()
    {
        DepthBufferFunction = CompareFunction.Equal,
        DepthBufferWriteEnable = false,
    };
    private Matrix _camera;
    private float _zoom;
    private bool _depthReady;
    private readonly VertexDeclaration _layout = new(
        new VertexElement(0, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(16, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 2),
        new VertexElement(32, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 3),
        new VertexElement(48, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(52, VertexElementFormat.Vector4, VertexElementUsage.TextureCoordinate, 4));
    private readonly VertexBufferBinding[] _bindings = new VertexBufferBinding[2];
    private readonly List<ModelMesh.Part> _pending = [];
    private Instance[] _instances = [];
    private DynamicVertexBuffer? _buffer;

    internal bool IsEmpty => _pending.Count == 0 && Geometry.IsEmpty;

    /// <summary>Loads the precompiled DesktopGL shader without requiring shader tools at runtime.</summary>
    internal ModelBatch(GraphicsDevice device)
    {
        _device = device;
        Geometry = new ModelGeometry();
        _site = new ConstructionSite(Geometry);
        using var resource = typeof(ModelBatch).Assembly.GetManifestResourceStream("Models.mgfxo")!;
        byte[] code = new byte[resource.Length];
        resource.ReadExactly(code);
        _effect = new Effect(device, code);
        _flashes = new ModelMuzzleFlashes(device);
    }

    /// <summary>Matches the isometric ground projection to the sprite camera's view.</summary>
    internal void Begin(float zoom, GraphicsQuality quality, bool airborne)
    {
        _zoom = zoom;
        if (quality != GraphicsQuality.High && _depth is not null)
        {
            _depth.Dispose();
            _depth = null;
        }

        // The ground prepass is valid for one color pass only. Aircraft are on a separate depth plane.
        bool useDepth = _depthReady && quality == GraphicsQuality.High && !airborne;
        _effect.CurrentTechnique = _effect.Techniques[quality == GraphicsQuality.Low ? "Low" :
            useDepth ? "High" : "Medium"];
        _depthReady = false;

        float width = _device.Viewport.Width / zoom;
        float height = _device.Viewport.Height / zoom;
        float distance = height * 2 + 1024;
        Vector3 eye = Vector3.Normalize(new Vector3(0, 1, MathF.Sqrt(2))) * distance;
        Matrix view = Matrix.CreateLookAt(eye, Vector3.Zero, Vector3.Up);
        Matrix projection = Matrix.CreateOrthographic(width, height, 1, distance * 2);
        _camera = view * projection;
        _effect.Parameters["ViewProjection"].SetValue(_camera);
        _flashes.Begin(view, projection);
    }

    /// <summary>Reuses the same instance groups for both depth projections.</summary>
    internal void PrepareLighting(Color background)
    {
        _depth ??= new ModelDepthMaps(_device, _effect);
        _depth.Render(_camera, _zoom, background, DrawDepth);
        _depthReady = true;
        _pending.Clear();
    }

    /// <summary>Retains instances for the second projection and then releases their slots.</summary>
    private void DrawDepth(bool keepInstances) => DrawParts(true, keepInstances);

    /// <summary>Packs the visible parts into their instance lists.</summary>
    internal void Add(ModelMesh mesh, GameEntity entity, Matrix world, Color color, ModelAnimationController? animation,
        Vector4 construction, DestructionStage? destruction)
    {
        if (entity is MobileEntity unit && animation is { Flash: > 0 })
        {
            _flashes.Add(unit, mesh.Pose, world, animation);
        }

        foreach (var part in mesh.Parts)
        {
            if (!ModelPose.IsVisible(part.Name, entity))
            {
                continue;
            }

            if (part.Instances.Count == 0)
            {
                _pending.Add(part);
            }

            Matrix matrix = mesh.Pose[part.Index] * world;
            if (destruction is { } death && part.Name != "Body" && entity is Vehicle or StructureEntity)
            {
                matrix *= death.Part(part.Index, mesh.Calibration.Diameter);
            }

            part.Instances.Add(new Instance(
                new Vector4(matrix.M11, matrix.M21, matrix.M31, matrix.M41),
                new Vector4(matrix.M12, matrix.M22, matrix.M32, matrix.M42),
                new Vector4(matrix.M13, matrix.M23, matrix.M33, matrix.M43),
                part.Team ? color : Color.Transparent, construction));
        }
    }

    /// <summary>Adds temporary construction geometry only during the camera color pass.</summary>
    internal void AddSite(ModelMesh mesh, Vector3 origin, float yaw, ConstructionStage stage,
        float seconds, GraphicsQuality quality)
    {
        _site.Add(mesh, origin, yaw, stage, seconds, quality);
    }

    /// <summary>Streams one contiguous buffer per primitive before resuming the sprite batch.</summary>
    internal void Flush(bool? preview)
    {
        if (preview is bool valid)
        {
            // Resolve just the nearest surface before blending, even on multi-part buildings.
            var technique = _effect.CurrentTechnique;
            _effect.CurrentTechnique = _effect.Techniques["Preview"];
            _effect.Parameters["PlacementColor"].SetValue(valid
                ? new Vector3(.18f, 1, .4f) : new Vector3(1, .18f, .12f));
            _device.BlendState = _depthOnly;
            DrawParts(false, true);
            _device.DepthStencilState = _surface;
            _device.BlendState = BlendState.AlphaBlend;
            DrawParts(false, false);
            _effect.CurrentTechnique = technique;
        }
        else
        {
            DrawParts(false, false);
        }

        _pending.Clear();
        Geometry.Flush(_device, _camera);
        _flashes.Flush();
    }

    /// <summary>Skips texture binding in depth passes.</summary>
    private void DrawParts(bool depth, bool keepInstances)
    {
        foreach (var part in _pending)
        {
            int count = part.Instances.Count;
            EnsureCapacity(count);
            part.Instances.CopyTo(_instances);
            if (!keepInstances)
            {
                part.Instances.Clear();
            }

            _buffer!.SetData(_instances, 0, count, SetDataOptions.Discard);
            _bindings[0] = new VertexBufferBinding(part.Vertices);
            _device.SetVertexBuffers(_bindings);
            _device.Indices = part.Indices;
            if (!depth)
            {
                _effect.Parameters["Diffuse"].SetValue(part.Texture);
                if (part.Normal is not null)
                {
                    _effect.Parameters["NormalMap"].SetValue(part.Normal);
                    _effect.Parameters["MaterialMap"].SetValue(part.Material);
                }
            }

            _effect.CurrentTechnique.Passes[0].Apply();
            _device.DrawInstancedPrimitives(PrimitiveType.TriangleList, 0, 0,
                part.Indices.IndexCount / 3, count);
        }
    }

    /// <summary>Grows the shared upload buffer only when a larger group appears.</summary>
    private void EnsureCapacity(int count)
    {
        if (_instances.Length >= count)
        {
            return;
        }

        int capacity = Math.Max(64, count * 2);
        _instances = new Instance[capacity];
        _buffer?.Dispose();
        _buffer = new DynamicVertexBuffer(_device, _layout, capacity, BufferUsage.WriteOnly);
        _bindings[1] = new VertexBufferBinding(_buffer, 0, 1);
    }

    /// <summary>Releases shader and instance resources.</summary>
    public void Dispose()
    {
        _depth?.Dispose();
        _depthOnly.Dispose();
        _surface.Dispose();
        _effect.Dispose();
        Geometry.Dispose();
        _flashes.Dispose();
        _buffer?.Dispose();
        _layout.Dispose();
    }
}
