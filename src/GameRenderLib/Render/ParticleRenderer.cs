using GameCoreLib.Combat;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Evaluates particles at the current effect age without advancing any simulation state.</summary>
internal sealed class ParticleRenderer : IDisposable
{
    private static readonly Color Ember = new(255, 99, 18);
    private static readonly Color Plasma = new(64, 183, 255);
    private Texture2D? _atlas;
    private DeterministicRandom _random;
    private Vector2 _center;

    /// <summary>Scales the secondary particles independently of blast radius and lifetime.</summary>
    internal GraphicsQuality Quality { get; set; } = GraphicsQuality.Medium;

    /// <summary>Releases the device-local texture when the level closes.</summary>
    public void Dispose() => _atlas?.Dispose();

    /// <summary>Starts a repeatable visual stream and rejects emitters well outside the viewport.</summary>
    private bool Begin(SpriteBatch batch, Vector2 position, Rectangle area, Guid id, int variant)
    {
        _center = position - area.Location.ToVector2();
        const int margin = 192;
        if (_center.X < -margin || _center.X > area.Width + margin ||
            _center.Y < -margin || _center.Y > area.Height + margin)
        {
            return false;
        }

        _atlas ??= ParticleAtlas.Create(batch.GraphicsDevice);
        _random = new DeterministicRandom(DeterministicRandom.CreateSeed(variant, id));
        return true;
    }

    /// <summary>Draws a building or oil-field emitter in its existing depth slot.</summary>
    internal void DrawLoop(SpriteBatch batch, EntityEffectSprite effect, Rectangle area, TimeSpan? time)
    {
        Vector2 anchor = effect.WorldPosition - new Vector2(0, effect.HeightInPixels);
        if (!Begin(batch, anchor, area, effect.Owner.Id, effect.AnimationIndex))
        {
            return;
        }

        float seconds = (float)time.GetValueOrDefault().TotalSeconds;
        float size = effect.Owner is OilPatch ? 1.15f : .85f + .08f * (effect.AnimationIndex % 3);
        if (effect.AnimationIndex < 15)
        {
            Smoke(batch, seconds, size);
        }
        else
        {
            Fire(batch, seconds, size, 1);
        }
    }

    /// <summary>Handles combat effects while leaving arbitrary map animations to the sprite renderer.</summary>
    internal bool TryDraw(SpriteBatch batch, VisualEffectEntity effect, Rectangle area)
    {
        int variant = effect.AnimationIndex;
        if (effect.IsComplete || !Begin(batch, EntityRenderer.GetVisualAnchor(effect), area, effect.Id, variant))
        {
            return true;
        }

        float age = (float)effect.ElapsedTicks / effect.DurationTicks;
        switch (effect.SpriteId)
        {
            case EffectFactory.ExplosionSpriteId:
                Blast(batch, age, BlastRadius(variant), Ember);
                return true;
            case EffectFactory.DebrisSpriteId:
                if (variant is >= 15 and <= 20)
                {
                    Fire(batch, (float)effect.ElapsedTicks / GameRules.TicksPerSecond, .8f,
                        Math.Min(1, (1 - age) * 4));
                }
                else if (variant is >= 9 and <= 14)
                {
                    Smoke(batch, (float)effect.ElapsedTicks / GameRules.TicksPerSecond, 1);
                }
                else
                {
                    Fragments(batch, age, variant);
                }

                return true;
            case 98 or 99 when variant is >= 0 and < 16:
                Jet(batch, age, JetDirection(variant));
                return true;
        }

        if (!WeaponCatalog.TryGet(effect.SourceWeaponId, out WeaponDefinition? weapon))
        {
            return false;
        }

        Color hue = weapon.Kind is ProjectileKind.Beam or ProjectileKind.Bolt or ProjectileKind.PlasmaArc
            || effect.SpriteId is 101 or 103 or 105 or 215 ? Plasma : Ember;
        Blast(batch, age, Math.Clamp(weapon.SplashRadiusInPixels, 8, 40), hue);
        return true;
    }

    /// <summary>Uses the destruction size classes and the weapon-specific impact variants.</summary>
    internal static float BlastRadius(int variant) => variant switch
    {
        0 => 51,
        1 => 37,
        2 or 3 => 28,
        4 or 5 => 20,
        7 => 6,  // Bullet strike.
        10 => 43, // Self-destruct.
        _ => 14,
    };

    /// <summary>Reverses the interleaved flame animation bank into screen-space headings.</summary>
    internal static Vector2 JetDirection(int variant)
    {
        int heading = variant % 2 == 0 ? -variant / 2 : (variant + 1) / 2;
        (float x, float y) = MathF.SinCos(heading * MathF.Tau / 16);
        return new Vector2(x, -y);
    }

    /// <summary>Draws the initial shock front, rolling fireball, drifting soot and cooling sparks.</summary>
    private void Blast(SpriteBatch batch, float age, float radius, Color hue)
    {
        bool small = radius <= 8;
        float expansion = 1 - MathF.Pow(1 - age, 5);
        float heat = Math.Max(0, 1 - age * 1.9f);
        float flash = Math.Max(0, 1 - age * 5);
        float density = Math.Min(1, age * 7) * (1 - age);
        Color ash = Color.Lerp(new Color(28, 24, 22), new Color(124, 119, 111), age * age);
        Color flame = Color.Lerp(hue, Color.LightYellow, heat * .52f);
        int count = small ? 2 : Count(5, 9, 15);
        for (int i = 0; i < count; i++)
        {
            float angle = (i + Random()) * MathF.Tau / count;
            (float x, float y) = MathF.SinCos(angle);
            Vector2 offset = new Vector2(x, y * .72f) * (radius * expansion * (.25f + Random() * .6f));
            offset.Y -= radius * age * (.7f + Random());
            offset.X += radius * age * age * .45f;
            float size = radius * (.55f + Random() * .8f) * (.35f + expansion + age * .4f);
            Draw(batch, ParticleAtlas.Cloud, offset, new Vector2(size), ash * density, angle + age);
            if (heat > 0)
            {
                Draw(batch, ParticleAtlas.Cloud, offset, new Vector2(size * MathF.Sqrt(heat) * 1.24f),
                    flame * Math.Min(1, heat * 2), angle - age);
            }
        }

        if (flash > 0 && !small && Quality != GraphicsQuality.Low)
        {
            Draw(batch, ParticleAtlas.Ring, Vector2.Zero, new Vector2(3.2f, 1.8f) * (radius * expansion),
                new Color(255, 219, 174, 60) * (.58f * flash), 0);
        }

        Glow(batch, Vector2.Zero, radius * (1.35f + expansion * 1.6f), hue, heat * .77f);
        Glow(batch, Vector2.Zero, radius * 1.8f, Color.White, flash * .8f);
        Sparks(batch, age, radius, hue, small ? 3 : Count(6, 12, 21));
    }

    /// <summary>Traces short incandescent trails along ballistic paths.</summary>
    private void Sparks(SpriteBatch batch, float age, float radius, Color hue, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = Random() * MathF.Tau;
            (float x, float y) = MathF.SinCos(angle);
            Vector2 velocity = new Vector2(x, y - .55f) * (1.2f + Random() * 2);
            float t = age * (1.1f + Random());
            if (t >= 1)
            {
                continue;
            }

            Vector2 offset = (velocity + new Vector2(0, 1.8f * t)) * (radius * t);
            float rotation = MathF.Atan2(velocity.Y + 3.6f * t, velocity.X);
            var extent = new Vector2(Math.Max(5, radius * .55f * (1 - t)), 3);
            Color color = Color.Lerp(Color.White, hue, t);
            Draw(batch, ParticleAtlas.Glow, offset, extent, color * (1 - t * t), rotation);
        }
    }

    /// <summary>Spins dark fragments through a rising arc before they settle and fade.</summary>
    private void Fragments(SpriteBatch batch, float age, int variant)
    {
        float reach = variant is 8 or 21 or 22 ? 46 : 23;
        Color material = variant >= 23 ? new Color(137, 65, 38) : new Color(146, 142, 135);
        int count = Count(3, 6, 9);
        float opacity = Math.Min(1, age * 10) * Math.Min(1, (1 - age) * 4);
        for (int i = 0; i < count; i++)
        {
            float t = Math.Min(1, age * (1 + Random() * .4f));
            float height = reach * (2 + 3 * Random()) * t * (1 - t);
            Vector2 offset = new Vector2(Signed(), Signed() * .55f) * (reach * t);
            offset.Y -= height;
            float size = 2 + Random() * 5;
            Draw(batch, ParticleAtlas.Chip, offset, new Vector2(size, size * .72f),
                material * opacity, t * Signed() * 14);
        }
    }

    /// <summary>Lets staggered puffs rise, expand, drift with the wind and disperse.</summary>
    private void Smoke(SpriteBatch batch, float seconds, float scale)
    {
        float phase = seconds * .51f + Random();
        int count = Count(5, 9, 14);
        for (int i = 0; i < count; i++)
        {
            float t = (phase + (float)i / count) % 1;
            float sway = MathF.Sin(t * 7 + phase * 3 + Random()) * 4;
            Vector2 offset = new(16 * t * t + sway + Signed() * (3 + 9 * t), -t * (51 + Random() * 12));
            float size = scale * (17 + 32 * t) * (.8f + Random() * .4f);
            float fade = Math.Min(1, t * 12) * (1 - t * t);
            Color soot = Color.Lerp(new Color(22, 21, 22), new Color(168, 165, 162), t * t);
            Draw(batch, ParticleAtlas.Cloud, offset * scale, new Vector2(size), soot * fade, t * 2 + i);
        }
    }

    /// <summary>Layers tapering tongues of fire over a warm glow and carries embers up the column.</summary>
    private void Fire(SpriteBatch batch, float seconds, float scale, float alpha)
    {
        float phase = seconds * 1.65f + Random();
        Glow(batch, new Vector2(0, -6), scale * 45, Ember, alpha * .52f);
        int count = Count(6, 11, 17);
        for (int i = 0; i < count; i++)
        {
            float t = (phase + (float)i / count) % 1;
            float breeze = 4 * MathF.Sin(phase * 5 + t * 3);
            float x = Signed() * 8 * (1 - t) + breeze * t;
            Vector2 offset = new Vector2(x, -t * (15 + 18 * Random())) * scale;
            float width = scale * (1 - t) * (10 + 9 * Random());
            Color flame = Color.Lerp(new Color(255, 242, 120), new Color(238, 49, 5), t);
            Draw(batch, ParticleAtlas.Cloud, offset, new Vector2(width, width * 1.8f),
                flame * (alpha * (1 - t * t)), breeze * .08f);
            if (i % 3 == 0)
            {
                offset.Y -= t * 17;
                offset.X += MathF.Sin(i + 8 * t) * 7;
                Glow(batch, offset, 4, Color.Gold, alpha * (1 - t));
            }
        }

        Glow(batch, new Vector2(0, -3), 16 * scale, Color.LightYellow, alpha * .48f);
    }

    /// <summary>Expands a directed stream of hot gas and cuts it off from the nozzle first.</summary>
    private void Jet(SpriteBatch batch, float age, Vector2 direction)
    {
        Vector2 normal = new(-direction.Y, direction.X);
        float start = Math.Max(0, (age - .58f) / .42f);
        float end = Math.Min(1, .12f + age * 2.7f);
        int count = Count(11, 16, 22);
        float fade = Math.Min(1, (1 - age) * 4);
        for (int i = count - 1; i >= 0; i--)
        {
            float t = MathHelper.Lerp(start, end, (i + .5f + Signed() * .15f) / count);
            Vector2 point = direction * (5 + t * 62) + normal * (Signed() * t * 6);
            Color hot = Color.Lerp(Color.LightYellow, Ember, t);
            Draw(batch, ParticleAtlas.Cloud, point, new Vector2(14 + t * 14), hot * fade, i + age * 6);
            Glow(batch, point, 15, Ember, fade * .25f);
        }
    }

    /// <summary>Adds light through the active premultiplied blend state without darkening the scene.</summary>
    private void Glow(SpriteBatch batch, Vector2 offset, float diameter, Color color, float intensity)
    {
        color.A = 0;
        Draw(batch, ParticleAtlas.Glow, offset, new Vector2(diameter), color * intensity, 0);
    }

    /// <summary>Enqueues one centered, world-sized particle in the caller's sprite batch.</summary>
    private void Draw(SpriteBatch batch, Rectangle mask, Vector2 offset, Vector2 size, Color tint, float angle)
    {
        if (tint.PackedValue != 0)
        {
            batch.Draw(_atlas!, _center + offset, mask, tint, angle, new Vector2(ParticleAtlas.Size / 2),
                size / ParticleAtlas.Size, SpriteEffects.None, 0);
        }
    }

    /// <summary>Returns the current particle budget for one emitter.</summary>
    private int Count(int low, int medium, int high) => Quality switch
    {
        GraphicsQuality.Low => low,
        GraphicsQuality.High => high,
        _ => medium,
    };

    /// <summary>Samples the emitter's local sequence in the half-open unit interval.</summary>
    private float Random() => (_random.Next() >> 8) * (1f / 16777216);

    /// <summary>Samples a displacement about zero.</summary>
    private float Signed() => 2 * Random() - 1;
}
