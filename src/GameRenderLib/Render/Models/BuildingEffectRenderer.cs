using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;

namespace GameCoreLib.Render;

/// <summary>Attaches operating effects to the current building pose before the next instance is sampled.</summary>
internal readonly struct BuildingEffectRenderer(
    ModelGeometry geometry, ModelPose pose, Matrix world, float time, GraphicsQuality quality)
{
    private static readonly Color Steam = new(228, 238, 245);
    private static readonly Color Cyan = new(0, 184, 255, 0);
    private static readonly Color Amber = new(255, 98, 12, 0);
    private static readonly Vector3 TowardsCamera = new(0, ModelAlignment.SinElevation, ModelAlignment.CosElevation);

    /// <summary>Gather sparks at the emitter up to the discharge event on frame 27.</summary>
    internal void Charge(Tower tower)
    {
        int frame = MuzzleCatalog.GetFiringFrameIndex(tower);
        if (!tower.IsFiring || tower.State != StructureState.Operational || frame >= 27)
        {
            return;
        }

        float fraction = (frame + 1) / 27f;
        Vector3 tip = Point(0, 2.85f, 0) + TowardsCamera * 3;
        geometry.Puff(tip, 6 + 13 * fraction, Cyan * fraction);
        geometry.Puff(tip, 2 + 5 * fraction, new Color(195, 245, 255, 0) * fraction);
        for (int i = 0; i < 4; i++)
        {
            float angle = time * 6 + i * MathHelper.PiOver2;
            Vector3 edge = tip + new Vector3(MathF.Cos(angle), .4f * MathF.Sin(3 * angle), MathF.Sin(angle)) *
                (18 - 8 * fraction);
            Arc(edge, tip, (.22f + .78f * fraction) * (.8f + .2f * MathF.Sin(angle)));
        }
    }

    /// <summary>Offsets identical machines without advancing a simulation random stream.</summary>
    internal static float LocalTime(Guid id, float seconds) =>
        seconds + (DeterministicRandom.CreateSeed(0, id) % 10000) * .001f;

    /// <summary>Leaves damage smoke and destruction to their own render passes.</summary>
    internal static float Strength(Building building)
    {
        if (building.State != StructureState.Operational || building.IsDestroyed)
        {
            return 0;
        }

        return building.DamageState == StructureDamageState.Critical ? .35f : 1;
    }

    /// <summary>Uses local model coordinates for fixed outlets and animated joints for moving parts.</summary>
    internal void Add(Building building, Vector3? repairTarget)
    {
        float strength = Strength(building);
        if (strength == 0)
        {
            return;
        }

        switch (building.DefinitionId)
        {
            case 77: // Microunit factory
                Plume(Point(-.88f, 3.16f, -.56f), 55, 10, Steam, time * .75f, strength);
                Plume(Point(.19f, 3.16f, -.56f), 53, 10, Steam, time * .8f + .35f, strength);
                break;
            case 80: // Macrounit factory
                Plume(Point(1.9f, 2.56f, -1.22f), 38, 21, Steam, time * .65f, strength, burst: true);
                Plume(Point(1.9f, 1.86f, .76f), 38, 21, Steam, time * .65f + .5f, strength, burst: true);
                break;
            case 86: // Power unit
                Plume(Point(-.35f, 2.77f, -.51f), 55, 11, Steam, time * .72f, strength);
                Insulators(strength);
                break;
            case 101: // Logic core
                Plume(Point(0, 1.58f, 0), 28, 5, Steam, time, strength);
                Plume(Point(-.4f, 1.76f, 1.62f), 23, 5, Steam, time + .35f, strength);
                Plume(Point(1.66f, 1.37f, -.88f), 24, 5, Steam, time + .7f, strength);
                break;
            case 81: // Armoury
                Plume(Point(1.2f, 4.14f, -.46f), 59, 15, new Color(195, 199, 193),
                    time * .55f, strength, burst: true);
                break;
            case 84: // Power station
                if (time % 1.6f < .84f && pose.Attachment("Arc1") is Matrix right &&
                    pose.Attachment("Arc-1") is Matrix left)
                {
                    Vector3 front = new(.28f, .13f, .31f);
                    Arc(Vector3.Transform(front, left * world), Vector3.Transform(front, right * world), strength);
                }
                break;
            case 90: // Thermal exchanger
                if (time % 1.6f < .4f && pose.Attachment("Contact") is Matrix contact)
                {
                    Arc(Vector3.Transform(Vector3.Up * .1f, contact * world),
                        Point(1.9f, .6f, -.96f), strength * .7f);
                }
                break;
            case 75: // Barracks
                Beacon("Beacon0", time, strength);
                Beacon("Beacon1", time + .24f, strength);
                break;
            case 96 or 98 when building.IsRepairingVehicle && repairTarget is Vector3 target:
                if (building.DefinitionId == 96)
                {
                    Weld("Crane", new Vector3(1.73f, -.19f, -.21f), target, time, strength);
                }
                else
                {
                    Weld("Servo0", new Vector3(1.68f, -2.15f, -.39f), target, time, strength);
                    Weld("Servo1", new Vector3(.83f, -2.15f, 1.64f), target, time + .28f, strength);
                }
                break;
            case 91: // Pig pen
                Plume(Point(0, 3.22f, 0), 55, 22, new Color(134, 241, 150), time * .6f, strength);
                break;
            case 73: // Clan hall
                Torch("Flame1", time, strength);
                Torch("Flame-1", time + .36f, strength);
                break;
            case 82: // Forge
                Forge(strength);
                break;
            case 100: // Alchemy hall
                Alchemy(strength);
                break;
            case 97: // Healing tent
                Water(strength);
                break;
        }
    }

    /// <summary>Transforms a fixed point on the building into the model batch's world space.</summary>
    private Vector3 Point(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), world);

    /// <summary>Drifts expanding cloudlets upward in a continuous stream or a short pressure release.</summary>
    private void Plume(Vector3 source, float height, float width, Color tint, float cycle, float strength,
        bool burst = false)
    {
        int count = quality switch { GraphicsQuality.Low => 7, GraphicsQuality.High => 18, _ => 12 };
        float phase = cycle % 1;
        float opacity = strength * (burst ? .35f * Math.Min(1, phase * 14) : .6f) * 16 / count;
        for (int i = 0; i < count; i++)
        {
            float offset = i / (float)count;
            float age = burst ? phase * .8f + offset * .2f : (phase + offset) % 1;

            float swirl = MathF.Sin(9 * age + i * 4.4f) + .65f * MathF.Sin(17 * age + i * 2.35f);
            float drift = swirl * (.11f + .43f * age) * width + age * age * height * .16f;
            float diameter = width * (.45f + age * 1.7f) * (.96f + .25f * MathF.Sin(i * 1.7f + age * 4));
            Vector3 center = source + new Vector3(drift, height * age, 0);
            geometry.Cloud(center, diameter, age * 3 + i, tint * (opacity * (1 - age) * (1 - age)));
        }
    }

    /// <summary>Slides the two discharges up the diverging sides of the three front insulators.</summary>
    private void Insulators(float strength)
    {
        float t = time % .95f / .72f;
        if (t >= 1)
        {
            return;
        }

        Vector3 middle = Vector3.Lerp(Point(1.94f, 3.64f, -.23f), Point(1.92f, 4.68f, -.3f), t);
        Vector3 left = Vector3.Lerp(Point(1.47f, 3.51f, 0), Point(.77f, 4.33f, .4f), t);
        Vector3 right = Vector3.Lerp(Point(2.28f, 3.6f, -.69f), Point(2.93f, 4.34f, -1.13f), t);
        Arc(left, middle, strength);
        Arc(middle, right, strength);
    }

    /// <summary>Changes the jagged path at short intervals while keeping both contacts fixed.</summary>
    private void Arc(Vector3 start, Vector3 end, float strength)
    {
        float step = MathF.Floor(time * 16);
        float flicker = MathF.Sin(step * 13.7f);
        if (flicker < -.93f)
        {
            return;
        }

        float light = strength * (.86f + .14f * flicker);
        int segments = quality == GraphicsQuality.Low ? 4 : 7;
        Vector3 previous = start;
        for (int i = 1; i <= segments; i++)
        {
            Vector3 next = Vector3.Lerp(start, end, i / (float)segments);
            if (i < segments)
            {
                next.X += MathF.Sin(i * 7.3f + step * 3.5f) * 1.1f;
                next.Y += MathF.Sin(i * 9.1f + step * 2.7f) * 1.6f;
            }

            Ray(previous, next, light);
            previous = next;
        }

        geometry.Puff(start, 5, Cyan * light);
        geometry.Puff(end, 5, Cyan * light);
        if (flicker > .65f)
        {
            Sparks(end, time * 5, 5, Cyan * light);
        }
    }

    /// <summary>Layers a narrow hot core over a wider translucent blue fringe.</summary>
    private void Ray(Vector3 start, Vector3 end, float light)
    {
        geometry.Beam(start, end, 2.8f, Cyan * (.65f * light), translucent: true);
        geometry.Beam(start, end, 1.1f, new Color(219, 255, 255, 0) * light, translucent: true);
    }

    /// <summary>Sweeps a pulsed welding beam from the moving tool across the docked vehicle.</summary>
    private void Weld(string tool, Vector3 tip, Vector3 target, float seconds, float strength)
    {
        if (seconds % .72f > .49f || pose.Attachment(tool) is not Matrix joint)
        {
            return;
        }

        Vector3 start = Vector3.Transform(tip, joint * world);
        Vector3 end = target + new Vector3(5 * MathF.Sin(seconds * 6), 0, 4 * MathF.Cos(seconds * 8));
        Ray(start, end, strength);
        geometry.Puff(start, 4, Cyan * strength);
        geometry.Puff(end, 8, new Color(144, 234, 255, 0) * strength);
        Sparks(end, seconds * 5, 10, new Color(255, 216, 112, 0) * strength);
    }

    /// <summary>Sends short bright flecks out from the source along falling arcs.</summary>
    private void Sparks(Vector3 source, float cycle, float reach, Color light)
    {
        int count = quality == GraphicsQuality.Low ? 2 : 5;
        for (int i = 0; i < count; i++)
        {
            float t = (cycle + i * .37f) % 1;
            float angle = i * 2.4f + MathF.Floor(cycle + i * .37f);
            Vector3 offset = new(MathF.Sin(angle) * t, t * (1.4f - 2 * t), MathF.Cos(angle) * t);
            geometry.Puff(source + offset * reach, 1.5f, light * (1 - t));
        }
    }

    /// <summary>Lights the entrance beacons in succession.</summary>
    private void Beacon(string name, float seconds, float strength)
    {
        if (seconds % 1.2f < .22f && pose.Attachment(name) is Matrix beacon)
        {
            Vector3 center = Vector3.Transform(new Vector3(.03f, .06f, .03f), beacon * world);
            geometry.Puff(center, 6, Amber * strength);
            geometry.Puff(center, 2, new Color(255, 245, 128, 0) * strength);
        }
    }

    /// <summary>Sets a flickering violet halo and rising motes around a moving flame.</summary>
    private void Torch(string name, float seconds, float strength)
    {
        if (pose.Attachment(name) is not Matrix flame)
        {
            return;
        }

        Vector3 center = Vector3.Transform(Vector3.Up * .8f, flame * world) + TowardsCamera * 6;
        Color violet = new Color(169, 50, 255, 0) * strength;
        geometry.Puff(center, 16 + 3 * MathF.Sin(17 * seconds), violet * .65f);
        for (int i = 0; i < 4; i++)
        {
            float t = (seconds * 1.3f + i * .25f) % 1;
            Vector3 mote = center + new Vector3(5 * MathF.Sin(i * 4 + t * 5), 28 * t, 0);
            geometry.Puff(mote, 2, violet * (1 - t));
        }
    }

    /// <summary>Pulses the hearth and chimney together and lets occasional embers escape.</summary>
    private void Forge(float strength)
    {
        Color glow = Amber * (strength * (.72f + .21f * MathF.Sin(9 * time) + .07f * MathF.Sin(23 * time)));
        Vector3 chimney = Point(0, 3.84f, -.18f);
        geometry.Puff(chimney, 13, glow);
        if (pose.Attachment("Embers") is Matrix embers)
        {
            geometry.Puff(Vector3.Transform(Vector3.UnitZ * .09f, embers * world), 10, glow);
        }

        if (time % 1.7f < .53f)
        {
            Sparks(chimney, time * 2, 14, glow);
        }
    }

    /// <summary>Alternates violet and rose highlights above the green cauldron.</summary>
    private void Alchemy(float strength)
    {
        float pulse = .5f + .5f * MathF.Sin(time * 4);
        if (pose.Attachment("Crystal") is Matrix crystal)
        {
            Vector3 center = Vector3.Transform(Vector3.Up * 1.1f, crystal * world) + TowardsCamera * 7;
            Color light = Color.Lerp(new Color(89, 42, 255, 0), new Color(243, 65, 158, 0), pulse);
            geometry.Puff(center, 18, light * (strength * (.42f + .48f * pulse)));
        }

        geometry.Puff(Point(-1.32f, .57f, 1.88f), 9, new Color(121, 255, 52, 0) * (strength * (1 - .5f * pulse)));
    }

    /// <summary>Expands a fading ripple across the moving water surface.</summary>
    private void Water(float strength)
    {
        if (pose.Attachment("Water") is not Matrix water)
        {
            return;
        }

        float t = time % 1;
        Vector3 center = Vector3.Transform(Vector3.Up * .03f, water * world);
        float radius = 7 * t;
        Color reflection = new Color(146, 242, 255, 0) * (strength * (1 - t));
        Vector3 previous = center + Vector3.UnitX * radius;
        for (int i = 1; i <= 12; i++)
        {
            float angle = i * MathF.Tau / 12;
            Vector3 next = center + new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * radius;
            geometry.Beam(previous, next, .9f, reflection, translucent: true);
            previous = next;
        }

        geometry.Puff(center + Vector3.UnitX * (2 * MathF.Sin(time * 5)), 2, reflection);
    }
}
