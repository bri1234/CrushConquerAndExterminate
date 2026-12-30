using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Builds one row of looping flight frames for each distinctive projectile.</summary>
internal static class ProjectileAtlas
{
    internal const int Size = 64;
    internal const int FrameCount = 8;
    internal const int Width = Size * FrameCount;
    private const int Height = Size * 7;

    private const int Pod = 0;
    private const int Seed = 1;
    private const int Missile = 2;
    private const int Pulse = 3;
    private const int Foam = 4;
    private const int Slime = 5;
    private const int Plasma = 6;

    /// <summary>Selects a frame by simulation time, leaving other shots to the general renderer.</summary>
    internal static (Rectangle Source, float Rotation)? GetFrame(int weaponId, int elapsedTicks, float heading)
    {
        int row = weaponId switch
        {
            55 => Pod,
            80 => Plasma,
            54 => Seed,
            56 => Missile,
            49 => Pulse,
            51 => Foam,
            38 => Slime,
            _ => -1,
        };

        if (row < 0)
        {
            return null;
        }

        var source = new Rectangle(elapsedTicks % FrameCount * Size, row * Size, Size, Size);
        return (source, row is Missile or Foam ? heading : 0);
    }

    /// <summary>Uploads the frames once for use with premultiplied alpha blending.</summary>
    internal static Texture2D Create(GraphicsDevice device)
    {
        var texture = new Texture2D(device, Width, Height);
        texture.SetData(CreatePixels());
        return texture;
    }

    /// <summary>Paints each sprite around its flight anchor, with clear gutters for filtering.</summary>
    internal static Color[] CreatePixels()
    {
        var pixels = new Color[Width * Height];
        for (int frame = 0; frame < FrameCount; frame++)
        {
            float phase = frame * MathF.Tau / FrameCount;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int i = y * Width + frame * Size + x;
                    int dx = x - Size / 2;
                    int dy = y - Size / 2;
                    float radius = MathF.Sqrt(dx * dx + dy * dy);
                    float angle = MathF.Atan2(dy, dx);

                    pixels[i + Pod * Size * Width] = PlasmaBall(radius, angle, phase);
                    pixels[i + Seed * Size * Width] = SeedSpark(radius, angle, phase);
                    pixels[i + Missile * Size * Width] = Interceptor(dx, dy, phase);
                    pixels[i + Pulse * Size * Width] = LaserPulse(radius, angle, phase);
                    pixels[i + Foam * Size * Width] = AcidFoam(dx, dy, phase);
                    pixels[i + Slime * Size * Width] = SlimeGlob(dx, dy, phase);
                    pixels[i + Plasma * Size * Width] = PlasmaOrb(radius, angle, phase);
                }
            }
        }

        return pixels;
    }

    /// <summary>Returns a soft peak with a finite outer edge.</summary>
    private static float Falloff(float distance, float width) =>
        MathHelper.SmoothStep(1, 0, MathF.Abs(distance) / width);

    /// <summary>Surrounds a flickering core with two moving crescents and an additive green halo.</summary>
    private static Color PlasmaBall(float radius, float angle, float phase)
    {
        float pulse = MathF.Sin(phase);
        float shell = 15 + pulse + .6f * MathF.Sin(3 * angle - phase);
        float rays = MathF.Cos(5 * angle + phase + .25f * radius) + MathF.Cos(8 * angle - phase);
        float core = Falloff(radius, 9 + 2 * pulse + 2 * rays);
        float outer = Math.Max(0, MathF.Cos(angle - phase - .6f));
        float inner = Math.Max(0, -MathF.Cos(angle + phase - .6f));
        float rim = Falloff(radius - shell, 1.6f);
        float arcs = outer * outer * Falloff(radius - shell + 1, 3) +
            inner * inner * Falloff(radius - shell + 4, 2.5f);
        float filaments = Falloff(radius - 9 - 2 * rays, 1.5f);
        float green = .4f * Falloff(radius, 28) + .21f * filaments + .2f * rim;
        float light = 1.65f * core + arcs;

        // Zero alpha preserves the terrain while the emitted light adds to it.
        return new Color(.78f * light, green + light, .13f * green + .32f * light, 0f);
    }

    /// <summary>Wraps a white-hot sphere in a rotating blue corona and two electric arcs.</summary>
    private static Color PlasmaOrb(float radius, float angle, float phase)
    {
        float shell = 8.5f + .8f * MathF.Sin(3 * angle + phase) + .5f * MathF.Sin(phase);
        float arc = Falloff(radius - shell, 2) * (.6f + .4f * MathF.Cos(2 * angle - phase));
        float core = Falloff(radius, shell);
        float halo = Falloff(radius, 19);
        return new Color(core * 1.6f + arc * .25f, core + arc + .37f * halo, halo + arc, 0f);
    }

    /// <summary>Turns the four gold points around a small white seed.</summary>
    private static Color SeedSpark(float radius, float angle, float phase)
    {
        float ray = MathF.Pow(Math.Max(0, MathF.Cos(4 * angle - phase)), 3);
        float edge = 3 + ray * (4.5f + .5f * MathF.Cos(phase));
        float heat = Falloff(radius, edge);
        if (radius <= edge)
        {
            return Color.Lerp(new Color(255, 166, 12), new Color(255, 255, 206), Math.Min(1, heat * 1.8f));
        }

        return new Color(255, 154, 12, 0) * (.6f * Falloff(radius, 10));
    }

    /// <summary>Opens the red disc into a luminous ring, then closes it on the next pulse.</summary>
    private static Color LaserPulse(float radius, float angle, float phase)
    {
        float open = .5f - .5f * MathF.Cos(phase);
        float edge = 5 + 2 * open;
        float ring = Falloff(radius - edge, 2);
        float glow = Falloff(radius - edge, 6);
        float core = (1 - open) * Falloff(radius, 7);
        float glint = ring * (.5f + .5f * MathF.Sin(3 * angle + phase));
        return new Color(core + ring + .55f * glow, .86f * core + .4f * glint,
            .9f * core + .25f * ring + .4f * glint, .7f * ring + core);
    }

    // The top half of the fuselage faces the light. The lower fins use the same outline in shade.
    private static readonly string[] Hull =
    [
        "DDDDD..................",
        ".DSSOHD................",
        "..DSSSOHD..............",
        "...DSSSSOHD............",
        "....DDDDDDDDDDDDDD.....",
        "..DSDHHHHHHHHHOSSSSD...",
        "..DHDSSSSSSSSSOSSSSSSD.",
        "..DSDMMMMMMMMMOMMMMMMMD",
    ];

    /// <summary>Draws swept metal fins, copper bands and a flickering exhaust facing aft.</summary>
    private static Color Interceptor(int x, int y, float phase)
    {
        if (Math.Abs(y) > 7 || x > 11)
        {
            return Color.Transparent;
        }

        if (x >= -11)
        {
            char part = Hull[7 - Math.Abs(y)][x + 11];
            Color metal = part switch
            {
                'D' => new Color(37, 39, 49),
                'M' => new Color(106, 118, 130),
                'S' => new Color(179, 194, 206),
                'H' => new Color(250, 253, 255),
                'O' => new Color(255, 144, 48),
                _ => Color.Transparent,
            };
            if (part != '.')
            {
                return y <= 0 ? metal : Color.Lerp(metal, Color.Black, .35f);
            }
        }

        float length = 17 + 3 * MathF.Sin(3 * phase) + MathF.Cos(y * 3 + phase);
        float t = (-9 - x) / length;
        if (t <= 0 || t >= 1)
        {
            return Color.Transparent;
        }

        float width = 2 + .6f * MathF.Sin(phase + x) + 2 * MathF.Sin(t * MathF.PI);
        float heat = 1 - t - MathF.Abs(y) / width;
        if (heat > 0)
        {
            return Color.Lerp(new Color(255, 85, 7), new Color(255, 255, 214), Math.Min(1, heat * 1.8f));
        }

        return new Color(255, 107, 12, 0) * (.5f * Falloff(heat, .8f));
    }

    /// <summary>Overlaps churning pale bubbles and releases smaller beads behind the head.</summary>
    private static Color AcidFoam(float x, float y, float phase)
    {
        if (x < -23 || x > 12 || MathF.Abs(y) > 12)
        {
            return Color.Transparent;
        }

        for (int i = 0; i < 10; i++)
        {
            float spin = phase + i * 2.4f;
            float dx = x - (5 - 2.8f * i + MathF.Cos(spin));
            float dy = y - MathF.Sin(spin) * (i == 0 ? 1 : 4);
            float radius = 6 - .5f * i + .7f * MathF.Cos(2 * spin);
            float r = MathF.Sqrt(dx * dx + dy * dy) / radius;
            if (r <= 1)
            {
                float shine = Falloff(r - .65f, .22f) * Math.Max(0, -(dx + dy) / radius);
                float light = .85f - .65f * r * r - .3f * dy / radius + shine;
                return Color.Lerp(new Color(81, 192, 27), new Color(255, 255, 225), Math.Clamp(light, 0, 1));
            }
        }

        return Color.Transparent;
    }

    /// <summary>Stretches a glossy mass while keeping its upper surface lit and its underside dark.</summary>
    private static Color SlimeGlob(float x, float y, float phase)
    {
        float stretch = MathF.Sin(phase);
        float u = x / (12 + 3 * stretch);
        float v = (y + x * .45f * MathF.Cos(phase)) / (8 - 1.5f * stretch);
        float ripple = MathF.Sin(6 * u + phase) * MathF.Cos(4 * v - phase);
        float surface = 1 - u * u - v * v + .37f * ripple;
        if (surface <= 0)
        {
            float dx = x + 15 + 2 * stretch;
            float dy = y - 5 * MathF.Cos(phase);
            return dx * dx + dy * dy < 3 ? new Color(126, 201, 28) : Color.Transparent;
        }

        float light = .52f * surface - .72f * v - .2f * u + .25f * ripple;
        float glint = Falloff(v + .45f + .18f * ripple, .21f) * Falloff(u + .15f, .65f);
        Color body = Color.Lerp(new Color(9, 47, 21), new Color(149, 230, 15), Math.Clamp(light, 0, 1));
        return Color.Lerp(body, new Color(241, 255, 160), glint);
    }
}
