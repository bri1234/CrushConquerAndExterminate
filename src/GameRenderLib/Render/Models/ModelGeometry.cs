using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Batches depth-tested procedural model faces, narrow beams and soft particles.</summary>
internal sealed class ModelGeometry : IDisposable
{
    private static readonly Vector3 Eye = new(0, ModelAlignment.SinElevation, ModelAlignment.CosElevation);
    private static readonly Vector3 Up = new(0, ModelAlignment.CosElevation, -ModelAlignment.SinElevation);
    private BasicEffect? _effect;
    private readonly List<VertexPositionColor> _faces = [];
    private readonly List<VertexPositionColor> _particles = [];
    private readonly List<VertexPositionColorTexture> _clouds = [];
    private VertexPositionColor[] _vertices = [];
    private VertexPositionColorTexture[] _cloudVertices = [];
    private Texture2D? _atlas;

    internal bool IsEmpty => _faces.Count == 0 && _particles.Count == 0 && _clouds.Count == 0;

    /// <summary>Appends one solid triangle in world space.</summary>
    internal void Face(Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        _faces.Add(new(a, color));
        _faces.Add(new(b, color));
        _faces.Add(new(c, color));
    }

    /// <summary>Builds a shaded oriented box from its center and three half axes.</summary>
    internal void Box(Vector3 center, Vector3 x, Vector3 y, Vector3 z, Color paint)
    {
        Panel(y, x, z, 1);
        Panel(-y, x, z, .38f);
        Panel(x, y, z, .59f);
        Panel(-x, y, z, .75f);
        Panel(z, x, y, .83f);
        Panel(-z, x, y, .51f);

        void Panel(Vector3 n, Vector3 u, Vector3 v, float brightness)
        {
            Color shade = Color.Lerp(Color.Black, paint, brightness);
            Vector3 p = center + n;
            Face(p - u - v, p + u - v, p + u + v, shade);
            Face(p - u - v, p - u + v, p + u + v, shade);
        }
    }

    /// <summary>Expands a world-space segment perpendicular to the camera for a stable width.</summary>
    internal void Beam(Vector3 a, Vector3 b, float width, Color color, bool translucent = false)
    {
        Vector3 side = Vector3.Cross(b - a, Eye);
        if (side.LengthSquared() < .0001f)
        {
            return;
        }

        side = Vector3.Normalize(side) * (width * .5f);
        var target = translucent ? _particles : _faces;
        target.Add(new(a - side, color));
        target.Add(new(a + side, color));
        target.Add(new(b + side, color));
        target.Add(new(a - side, color));
        target.Add(new(b + side, color));
        target.Add(new(b - side, color));
    }

    /// <summary>Places a soft, irregular cloud in the model depth buffer's coordinate system.</summary>
    internal void Cloud(Vector3 center, float diameter, float angle, Color tint)
    {
        (float sin, float cos) = MathF.SinCos(angle);
        Vector3 right = (Vector3.UnitX * cos + Up * sin) * (diameter * .5f);
        Vector3 up = (Up * cos - Vector3.UnitX * sin) * (diameter * .5f);
        // The cloud mask occupies the top-left quarter of the shared particle atlas.
        var a = new VertexPositionColorTexture(center - right + up, tint, Vector2.Zero);
        var b = new VertexPositionColorTexture(center + right + up, tint, new Vector2(.5f, 0));
        var c = new VertexPositionColorTexture(center + right - up, tint, new Vector2(.5f));
        var d = new VertexPositionColorTexture(center - right - up, tint, new Vector2(0, .5f));
        _clouds.Add(a);
        _clouds.Add(b);
        _clouds.Add(c);
        _clouds.Add(a);
        _clouds.Add(c);
        _clouds.Add(d);
    }

    /// <summary>Fades a billboard from its colored center to a transparent contour.</summary>
    internal void Puff(Vector3 point, float radius, Color color)
    {
        Vector3 previous = point + Vector3.UnitX * radius;
        for (int i = 1; i <= 8; i++)
        {
            (float y, float x) = MathF.SinCos(i * MathF.PI / 4);
            Vector3 next = point + (Vector3.UnitX * x + Up * y) * radius;
            _particles.Add(new(point, color));
            _particles.Add(new(previous, Color.Transparent));
            _particles.Add(new(next, Color.Transparent));
            previous = next;
        }
    }

    /// <summary>Draws the opaque site first so dust and light respect its depth.</summary>
    internal void Flush(GraphicsDevice device, Matrix camera)
    {
        if (IsEmpty)
        {
            return;
        }

        _effect ??= new BasicEffect(device) { VertexColorEnabled = true };
        _effect.Projection = camera;
        _effect.CurrentTechnique.Passes[0].Apply();
        Submit(device, _faces, ref _vertices);
        device.DepthStencilState = DepthStencilState.DepthRead;
        device.BlendState = BlendState.AlphaBlend;
        if (_clouds.Count > 0)
        {
            _effect.Texture = _atlas ??= ParticleAtlas.Create(device);
            _effect.TextureEnabled = true;
            _effect.CurrentTechnique.Passes[0].Apply();
            Submit(device, _clouds, ref _cloudVertices);
            _effect.TextureEnabled = false;
            _effect.CurrentTechnique.Passes[0].Apply();
        }

        Submit(device, _particles, ref _vertices);
    }

    /// <summary>Reuses the largest staging array across sites and frames.</summary>
    private static void Submit<T>(GraphicsDevice device, List<T> vertices, ref T[] buffer) where T : struct, IVertexType
    {
        if (vertices.Count == 0)
        {
            return;
        }

        if (buffer.Length < vertices.Count)
        {
            buffer = new T[vertices.Count * 2];
        }

        vertices.CopyTo(buffer);
        device.DrawUserPrimitives(PrimitiveType.TriangleList, buffer, 0, vertices.Count / 3);
        vertices.Clear();
    }

    /// <summary>Releases the shader and particle masks with the owning model batch.</summary>
    public void Dispose()
    {
        _atlas?.Dispose();
        _effect?.Dispose();
    }
}
