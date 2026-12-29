using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework.Graphics;
using SharpGLTF.Schema2;

namespace GameCoreLib.Render;

/// <summary>GPU geometry and embedded textures shared by all instances of a GLB.</summary>
internal sealed class ModelMesh : IDisposable
{
    /// <summary>Retains the GLB tangent sign for mirrored UV islands.</summary>
    private readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector2 UV, Vector4 Tangent)
    {
        internal static readonly VertexDeclaration Layout = new(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(32, VertexElementFormat.Vector4, VertexElementUsage.Tangent, 0));
    }

    /// <summary>A rigid mesh primitive with its glTF node transform.</summary>
    internal sealed record Part(int Index, string Name, VertexBuffer Vertices, IndexBuffer Indices,
        Texture2D Texture, Texture2D? Normal, Texture2D? Material, bool Team)
    {
        internal List<ModelBatch.Instance> Instances { get; } = [];
    }

    private readonly List<Part> _parts = [];
    private readonly Dictionary<int, Texture2D> _textures = [];

    internal ModelPose Pose { get; private set; } = null!;
    internal GameSpriteFaction Faction { get; private init; }
    internal ModelCalibration Calibration { get; private init; } = null!;
    internal IReadOnlyList<Part> Parts => _parts;

    /// <summary>Loads all rigid parts, releasing partial uploads on failure.</summary>
    internal static ModelMesh Load(GraphicsDevice device, string path, ModelCalibration calibration,
        GameSpriteFaction faction, bool detailed)
    {
        var model = new ModelMesh { Calibration = calibration, Faction = faction };
        try
        {
            ModelRoot root = ModelRoot.Load(path);
            model.Pose = new ModelPose(root);
            foreach (Node node in root.LogicalNodes)
            {
                if (node.Mesh is null)
                {
                    continue;
                }

                foreach (MeshPrimitive primitive in node.Mesh.Primitives)
                {
                    model.Upload(device, node, primitive, detailed);
                }
            }

            return model;
        }
        catch
        {
            model.Dispose();
            throw;
        }
    }

    /// <summary>Uploads the indexed triangles and the textures required by the active preset.</summary>
    private void Upload(GraphicsDevice device, Node node, MeshPrimitive primitive, bool detailed)
    {
        var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
        var normals = primitive.GetVertexAccessor("NORMAL").AsVector3Array();
        var uv = primitive.GetVertexAccessor("TEXCOORD_0").AsVector2Array();
        var tangents = primitive.GetVertexAccessor("TANGENT").AsVector4Array();
        var vertices = new Vertex[positions.Count];
        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = new Vertex(positions[i], normals[i], uv[i], tangents[i]);
        }

        int[] indices = primitive.GetIndices().Select(index => (int)index).ToArray();
        var texture = GetTexture(device, primitive, "BaseColor");
        var normal = detailed ? GetTexture(device, primitive, "Normal") : null;
        var material = detailed ? GetTexture(device, primitive, "MetallicRoughness") : null;

        var vb = new VertexBuffer(device, Vertex.Layout, vertices.Length, BufferUsage.WriteOnly);
        IndexBuffer ib;
        try
        {
            ib = new IndexBuffer(device, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.WriteOnly);
        }
        catch
        {
            vb.Dispose();
            throw;
        }

        _parts.Add(new Part(node.LogicalIndex, node.Name, vb, ib, texture, normal, material, primitive.Material.Name == "TeamColor"));
        vb.SetData(vertices);
        ib.SetData(indices);
    }

    /// <summary>Shares each embedded image between the faction and team material.</summary>
    private Texture2D GetTexture(GraphicsDevice device, MeshPrimitive primitive, string channel)
    {
        var image = primitive.Material.FindChannel(channel)?.Texture?.PrimaryImage
            ?? throw new InvalidDataException($"Missing {channel} texture.");
        if (!_textures.TryGetValue(image.LogicalIndex, out Texture2D? texture))
        {
            using var stream = new MemoryStream(image.Content.Content.ToArray());
            texture = Texture2D.FromStream(device, stream);
            _textures.Add(image.LogicalIndex, texture);
        }

        return texture;
    }

    /// <summary>Releases GPU buffers and shared textures.</summary>
    public void Dispose()
    {
        foreach (Part part in _parts)
        {
            part.Vertices.Dispose();
            part.Indices.Dispose();
        }

        foreach (Texture2D texture in _textures.Values)
        {
            texture.Dispose();
        }
    }
}
