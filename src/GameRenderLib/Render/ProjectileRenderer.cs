using GameCoreLib.Combat;
using GameCoreLib.Entity;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Draws flight bodies and exhaust from the simulation's sampled trajectory.</summary>
internal sealed class ProjectileRenderer : IDisposable
{
    /// <summary>Project aircraft altitude like the carrier, preserving the projectile's own arc.</summary>
    internal static float VisualHeight(Projectile shot)
    {
        float t = shot.ElapsedTicks / (float)Math.Max(1, shot.TotalFlightTicks);
        return shot.HeightInPixels - .5f * MathHelper.Lerp(shot.LaunchHeightInPixels, shot.ImpactHeightInPixels, t);
    }

    private Texture2D? _atlas;
    private Texture2D? _flightAtlas;
    private static readonly Color Fire = new(255, 116, 22, 0);
    private static readonly Color Blue = new(46, 160, 255, 0);

    /// <summary>Fades the instant shot before the impact sparks settle.</summary>
    internal void DrawTracer(SpriteBatch batch, VisualEffectEntity hit, Rectangle area)
    {
        if (hit.Tracer is not { } trace || hit.ElapsedTicks >= 3)
        {
            return;
        }

        Vector2 start = trace.Origin.ToVector2() - area.Location.ToVector2() - Vector2.UnitY * (trace.Height * .5f);
        Vector2 delta = EntityRenderer.GetVisualAnchor(hit) - area.Location.ToVector2() - start;
        bool bolt = hit.SourceWeaponId == 67;
        float length = delta.Length();
        float fraction = bolt ? 1 : Math.Min(1, 38 / Math.Max(1, length));
        float t = bolt ? .5f : MathHelper.Lerp(fraction * .5f, 1 - fraction * .5f, (hit.ElapsedTicks + 1) / 3f);
        Mark(batch, start + delta * t, MathF.Atan2(delta.Y, delta.X), length * fraction,
            bolt ? 6 : 2.8f, (bolt ? Blue : new Color(255, 207, 101, 0)) * (1 - hit.ElapsedTicks / 3f));
    }

    /// <summary>Uses the slope of the height curve to pitch ballistic rounds and falling bombs.</summary>
    internal static Vector3 Heading(Projectile shot, ProjectileKind kind)
    {
        float t = Math.Clamp(shot.ElapsedTicks / (float)Math.Max(1, shot.TotalFlightTicks), 0, 1);
        Vector2 from = kind == ProjectileKind.Homing ? shot.Position.ToVector2() : shot.LaunchPosition.ToVector2();
        Vector3 axis = ModelAlignment.Ground(shot.TargetPosition.ToVector2() - from);
        if (kind == ProjectileKind.SalvoArc)
        {
            axis *= 2 * t;
        }

        axis.Y = ((shot.ImpactHeightInPixels - shot.LaunchHeightInPixels) * .5f +
            4 * shot.ApexHeightInPixels * (1 - 2 * t)) / ModelAlignment.CosElevation;
        return axis.LengthSquared() < .001f ? Vector3.Down : Vector3.Normalize(axis);
    }

    /// <summary>Draws small silhouettes and luminosity in the sorted map pass.</summary>
    internal void Draw(SpriteBatch batch, Projectile shot, Rectangle area, ModelRenderer models,
        GraphicsQuality quality, bool shadow)
    {
        if (!WeaponCatalog.TryGet(shot.WeaponId, out var weapon))
        {
            return;
        }

        Vector2 ground = shot.Position.ToVector2();
        Vector2 pixel = ground - area.Location.ToVector2();
        if (!shadow)
        {
            pixel.Y -= VisualHeight(shot);
        }

        if (pixel.X < -80 || pixel.Y < -80 || pixel.X > area.Width + 80 || pixel.Y > area.Height + 80)
        {
            return;
        }

        bool bomb = weapon.Kind == ProjectileKind.Bomb;
        bool heavy = weapon.Kind == ProjectileKind.SalvoArc;
        if (shadow)
        {
            if (bomb || heavy || !weapon.Flags.HasFlag(WeaponFlags.NoCompanionObject))
            {
                Mark(batch, pixel, 0, bomb || heavy ? 18 : 10, bomb || heavy ? 9 : 5, Color.Black * .8f);
            }

            return;
        }

        Vector3 axis = Heading(shot, weapon.Kind);
        Vector2 direction = ModelAlignment.Project(axis);
        float angle = MathF.Atan2(direction.Y, direction.X);
        if (ProjectileAtlas.GetFrame(shot.WeaponId, shot.ElapsedTicks, angle) is { } frame)
        {
            _flightAtlas ??= ProjectileAtlas.Create(batch.GraphicsDevice);
            batch.Draw(_flightAtlas, pixel, frame.Source, Color.White, frame.Rotation,
                new Vector2(ProjectileAtlas.Size / 2), 1f, SpriteEffects.None, 0);
            return;
        }

        direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        bool rocket = heavy || weapon.Kind == ProjectileKind.Homing;
        if (rocket)
        {
            int count = quality switch { GraphicsQuality.Low => 3, GraphicsQuality.High => 11, _ => 6 };
            float trail = Math.Min(35, Vector2.Distance(shot.LaunchPosition.ToVector2(), ground) + shot.ElapsedTicks * 2);
            Vector2 exhaust = pixel - direction * (heavy ? 6 : 4);
            for (int i = count; i > 0; i--)
            {
                float t = i / (float)count;
                float radius = 4 + t * 9;
                Mark(batch, exhaust - direction * (trail * t), t * 7, radius, radius,
                    Color.LightGray * ((1 - t) * .46f), ParticleAtlas.Cloud);
            }

            Mark(batch, exhaust, angle, 15, 9, Fire);
            Mark(batch, exhaust, angle, 8, 4, new Color(255, 242, 170, 0));
        }

        if (bomb || heavy)
        {
            Vector3 center = models.WorldPoint(ground) + Vector3.Up * (VisualHeight(shot) / ModelAlignment.CosElevation);
            AddOrdnance(models.Geometry, center, axis, bomb);
            return;
        }

        if (weapon.Kind == ProjectileKind.PlasmaArc || EntityRenderer.UsesAdditiveFlightSprite(shot)
            || shot.WeaponId is 8 or 18 or 22 or 26 or 29 or 33 or 43 or 47 or 68 or 70 or 71 or 78 or 80 or 84 or 87)
        {
            Color hue = shot.WeaponId == 33 ? new Color(108, 255, 51, 0) : Blue;
            bool laser = shot.WeaponId == 8;
            Mark(batch, pixel - direction * 5, angle, laser ? 36 : 24, laser ? 4 : 11, hue);
            Mark(batch, pixel, angle, laser ? 21 : 8, laser ? 2 : 7, new Color(218, 253, 255, 0));
            return;
        }

        bool arrow = shot.WeaponId is 15 or 82;
        float length = arrow ? 14 : rocket ? 10 : 6;
        if (!rocket && !arrow)
        {
            Mark(batch, pixel - direction * 4, angle, 18, 5, Fire);
        }

        Mark(batch, pixel, angle, length * 1.4f, arrow ? 2 : 5, Color.DarkSlateGray, ParticleAtlas.Chip);
        Mark(batch, pixel - new Vector2(0, .6f), angle, length, 2.6f, rocket || arrow ? Color.White : Color.Gold);
        Mark(batch, pixel + direction * (length * .4f), angle, 4, 3, rocket ? Color.OrangeRed : Color.White);
    }

    /// <summary>Builds a shaded six-sided body with a distinct nose cone and tail fins.</summary>
    private static void AddOrdnance(ModelGeometry mesh, Vector3 center, Vector3 axis, bool bomb)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) > .95f ? Vector3.Right : Vector3.Up));
        Vector3 up = Vector3.Cross(right, axis);
        Color paint = bomb ? new Color(122, 128, 77) : new Color(204, 211, 206);
        float radius = bomb ? 3.8f : 2.4f;
        Vector3 tail = center - 5 * axis;
        Vector3 nose = center + 3 * axis;
        Vector3 previous = right * radius;
        for (int i = 1; i <= 6; i++)
        {
            (float s, float c) = MathF.SinCos(i * MathF.Tau / 6);
            Vector3 next = (right * c + up * s) * radius;
            float light = .63f + .35f * Vector3.Dot((previous + next) / (radius * 2), new Vector3(-.5f, .8f, .3f));
            Color shade = Color.Lerp(Color.Black, paint, light);
            mesh.Face(tail + previous, tail + next, nose + next, shade);
            mesh.Face(tail + previous, nose + previous, nose + next, shade);
            mesh.Face(nose + previous, nose + next, nose + 5 * axis, bomb ? shade : Color.IndianRed);
            mesh.Face(tail + previous, tail + next, tail, Color.DimGray);
            if (i % 2 == 0)
            {
                mesh.Face(tail, tail + next * 1.65f - 2 * axis, center + next, Color.SlateGray);
            }

            previous = next;
        }
    }

    /// <summary>Scales a shared premultiplied procedural mask in map pixels.</summary>
    private void Mark(SpriteBatch batch, Vector2 position, float angle, float width, float height, Color color,
        Rectangle? source = null)
    {
        _atlas ??= ParticleAtlas.Create(batch.GraphicsDevice);
        batch.Draw(_atlas, position, source ?? ParticleAtlas.Glow, color, angle, new Vector2(32),
            new Vector2(width, height) / 64, SpriteEffects.None, 0);
    }

    /// <summary>Releases the shared masks.</summary>
    public void Dispose()
    {
        _atlas?.Dispose();
        _flightAtlas?.Dispose();
    }
}
