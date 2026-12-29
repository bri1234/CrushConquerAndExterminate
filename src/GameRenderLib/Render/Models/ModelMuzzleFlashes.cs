using GameCoreLib.Entity;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Draws a depth-tested burst at the animated muzzle of each weapon that just discharged.</summary>
internal sealed class ModelMuzzleFlashes : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly BasicEffect _effect;
    private VertexPositionColor[] _vertices = new VertexPositionColor[192];
    private int _count;

    /// <summary>Uses the built-in color shader for an additive, unlit flash.</summary>
    internal ModelMuzzleFlashes(GraphicsDevice device)
    {
        _device = device;
        _effect = new BasicEffect(device) { VertexColorEnabled = true };
    }

    /// <summary>Shares the model camera and depth buffer.</summary>
    internal void Begin(Matrix view, Matrix projection)
    {
        _effect.View = view;
        _effect.Projection = projection;
    }

    /// <summary>Offsets are measured at the weapon tips in local GLB coordinates, before recoil.</summary>
    internal void Add(MobileEntity unit, ModelPose pose, Matrix world, ModelAnimationController animation)
    {
        bool odd = (unit.MuzzleGroupIndex & 1) != 0;
        switch (unit.DefinitionId)
        {
            case 6: Tip("Weapon", 0.36f, -0.14f, 0.28f); break;
            case 8: Tip("Forearm-1", -0.22f, -0.25f, 0.25f); break;
            case 11: Tip("Cannon", 0.09f, 0.18f, 0.21f); break;
            case 15: Tip("Weapon", -0.26f, 0.58f, -0.34f); break;
            case 16: Tip("Weapon", 0, 0.23f, 0.41f); break;
            case 17:
                Tip("Body", -0.47f, 0.87f, 0.36f);
                Tip("Body", 0.53f, 0.87f, 0.41f);
                break;
            case 18: Tip("Weapon", 0.48f, 0.05f, 0.26f); break;
            case 20: Tip("Forearm-1", 0.01f, -0.24f, 0.99f); break;

            case 51: Tip("Body", odd ? 0.42f : -0.42f, 0.44f, 0.8f); break;
            case 52: Tip("Barrel", 0, 0.06f, 0.53f); break;
            case 53: Tip("Barrel", 0, 0.12f, 1.09f); break;
            case 54: Tip("Barrel", 0, 0.14f, 1.27f); break;
            case 55: Tip("Mount", ((unit.MuzzleGroupIndex + 1) % 3 - 1) * 0.38f, 0.35f, 1.08f); break;
            case 56:
                Tip("Barrel", -0.42f, 0.29f, 1.88f);
                Tip("Barrel", 0.42f, 0.29f, 1.88f);
                break;
            case 57 when animation.SecondaryShot:
                Tip("Mount", -0.58f, 0.28f, 0.73f);
                Tip("Mount", 0.58f, 0.28f, 0.73f);
                break;
            case 57: Tip("Gatling", 0, 0, 0.94f); break;
            case 58: Tip("Rider", 0.08f, 0.46f, 1.15f); break;
            case 60: Tip("Barrel", 0, 0.2f, 1.04f); break;
            case 61: Tip("Barrel", 0, 0.32f, 1.57f); break;
            case 62: Tip("Barrel", 0, 0.39f, 1.75f); break;
            case 63: Tip("Turret", odd ? 0.51f : -0.51f, 0.48f, 1.14f); break;
            case 65: Tip("Body", 0, 0.35f, 0.70f); break;
            case 66: Tip("Body", 0, 1.31f, 0.68f); break;
            case 68: Tip("Barrel", 0, 0.14f, 1.35f); break;
            case 69:
                Tip("Dome", -0.13f, 0.87f, 0.86f);
                Tip("Dome", 0.13f, 0.87f, 0.86f);
                break;
            case 70: Tip("Barrel", 0, 0.32f, 1.62f); break;
            case 71: Tip("Barrel", odd ? 0.35f : -0.35f, 0.33f, 0.9f); break;

            case 124:
                Tip("Body", -0.33f, -0.04f, 1.65f);
                Tip("Body", 0.33f, -0.04f, 1.65f);
                break;
            case 125: Tip("Gun", 0, 0.25f, 1.10f); break;
            case 126: Tip("Body", 0, 0.1f, 0.98f); break;
            case 148: Tip("Forearm1", 0, -0.1f, 0.41f); break;
            case 149 when animation.SecondaryShot: Tip("Body", 0, 0.7f, 1); break;
            case 149:
                Tip("Gun1", 0.40f, -0.3f, 1.2f);
                Tip("Gun-1", -0.40f, -0.3f, 1.17f);
                break;
            case 150: Tip("Barrel", 0, 0.14f, 2.51f); break;
            case 154: Tip("Barrel", 0, 0.12f, 2.74f); break;
        }

        // Throws, bows, flame jets and area effects have no conventional muzzle flash.
        void Tip(string name, float x, float y, float z)
        {
            if (pose.Attachment(name) is Matrix attachment)
            {
                Vector3 center = Vector3.Transform(new Vector3(x, y, z), attachment * world);
                float size = unit is Infantry ? 3.5f : 5.5f;
                Color color = unit.DefinitionId is 18 or 20 or 70 or 154 ? new Color(120, 225, 255) : new Color(255, 190, 75);
                Burst(center, size * animation.Flash, color);
            }
        }
    }

    /// <summary>Builds a small camera-facing star with a bright center and fading edges.</summary>
    private void Burst(Vector3 center, float radius, Color color)
    {
        if (_count + 24 > _vertices.Length)
        {
            Array.Resize(ref _vertices, _vertices.Length * 2);
        }

        Vector3 right = Vector3.UnitX * radius;
        Vector3 up = new Vector3(0, ModelAlignment.CosElevation, -ModelAlignment.SinElevation) * radius;
        Vector3 previous = right;
        for (int i = 1; i <= 8; i++)
        {
            float angle = i * MathF.PI / 4;
            Vector3 next = (right * MathF.Cos(angle) + up * MathF.Sin(angle)) * (i % 2 == 0 ? 1 : 0.55f);
            _vertices[_count++] = new VertexPositionColor(center, color);
            _vertices[_count++] = new VertexPositionColor(center + previous, Color.Black);
            _vertices[_count++] = new VertexPositionColor(center + next, Color.Black);
            previous = next;
        }
    }

    /// <summary>Submits all bursts in the current group after its opaque geometry.</summary>
    internal void Flush()
    {
        if (_count == 0)
        {
            return;
        }

        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.BlendState = BlendState.Additive;
        _effect.CurrentTechnique.Passes[0].Apply();
        _device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, _count / 3);
        _count = 0;
    }

    /// <summary>Releases the effect with the owning model batch.</summary>
    public void Dispose() => _effect.Dispose();
}
