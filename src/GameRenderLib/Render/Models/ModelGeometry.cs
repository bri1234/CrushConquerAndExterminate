using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Batches depth-tested procedural model faces, narrow beams and soft particles.</summary>
internal sealed class ModelGeometry(GraphicsDevice device) : IDisposable
{
    private static readonly Vector3 Eye = new(0, ModelAlignment.SinElevation, ModelAlignment.CosElevation);
    private static readonly Vector3 Up = new(0, ModelAlignment.CosElevation, -ModelAlignment.SinElevation);
    private readonly BasicEffect _effect = new(device) { VertexColorEnabled = true };
    private readonly List<VertexPositionColor> _faces = [];
    private readonly List<VertexPositionColor> _particles = [];
    private VertexPositionColor[] _vertices = [];

    internal bool IsEmpty => _faces.Count == 0 && _particles.Count == 0;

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
    internal void Beam(Vector3 a, Vector3 b, float width, Color color)
    {
        Vector3 side = Vector3.Cross(b - a, Eye);
        if (side.LengthSquared() < .0001f)
        {
            return;
        }

        side = Vector3.Normalize(side) * (width * .5f);
        Face(a - side, a + side, b + side, color);
        Face(a - side, b + side, b - side, color);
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
    internal void Flush(Matrix camera)
    {
        if (_faces.Count == 0 && _particles.Count == 0)
        {
            return;
        }

        _effect.Projection = camera;
        _effect.CurrentTechnique.Passes[0].Apply();
        Submit(_faces);
        device.DepthStencilState = DepthStencilState.DepthRead;
        device.BlendState = BlendState.AlphaBlend;
        Submit(_particles);
    }

    /// <summary>Reuses the largest staging array across sites and frames.</summary>
    private void Submit(List<VertexPositionColor> vertices)
    {
        if (vertices.Count == 0)
        {
            return;
        }

        if (_vertices.Length < vertices.Count)
        {
            _vertices = new VertexPositionColor[vertices.Count * 2];
        }

        vertices.CopyTo(_vertices);
        device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, vertices.Count / 3);
        vertices.Clear();
    }

    /// <summary>Releases the basic effect with the owning model batch.</summary>
    public void Dispose() => _effect.Dispose();
}
