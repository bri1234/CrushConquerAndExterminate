using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Render;

/// <summary>Builds temporary faction-specific geometry around the calibrated footprint.</summary>
internal sealed class ConstructionSite(ModelGeometry geometry)
{
    private static readonly Color Steel = new(96, 109, 118);
    private static readonly Color Brass = new(233, 160, 51);
    private static readonly Color Cyan = new(78, 238, 255);
    private readonly ModelGeometry _geometry = geometry;

    /// <summary>Keeps all site dimensions in the same world coordinates as the building.</summary>
    internal void Add(ModelMesh mesh, Vector3 origin, float yaw, ConstructionStage stage,
        float seconds, GraphicsQuality quality)
    {
        ModelCalibration model = mesh.Calibration;
        float setup = MathHelper.SmoothStep(0, 1, stage.Progress / .1f);
        float release = 1 - MathHelper.SmoothStep(0, 1, (stage.Progress - .83f) / .17f);
        if (release <= 0 || stage.Motion >= 1)
        {
            return;
        }

        int detail = quality switch { GraphicsQuality.Low => 1, GraphicsQuality.High => 3, _ => 2 };
        float size = (.38f + .62f * setup) * (1 - stage.Motion);
        Matrix rotation = Matrix.CreateRotationY(yaw);
        Vector3 u = rotation.Right * (model.ShadowWidth * .47f * size);
        Vector3 v = rotation.Backward * (model.ShadowHeight / ModelAlignment.SinElevation * .47f * size);
        Vector3 ground = origin + Vector3.Up * (model.Bottom - .4f);
        float height = stage.Cut(model) - model.Bottom;
        float phase = seconds + model.Scale * .5f;
        if (mesh.Faction == GameSpriteFaction.Ashborn)
        {
            Grow(ground, u, v, height, phase, detail, release);
            return;
        }

        bool robotic = mesh.Faction == GameSpriteFaction.Mechanoids;
        Vector3 lift = Vector3.Up * (1.3f * release);
        Color seam = robotic ? new Color(50, 109, 133) : new Color(51, 49, 45);
        for (int line = -2; line <= 2; line++)
        {
            Vector3 x = u * (line / 3f);
            Vector3 z = v * (line / 3f);
            _geometry.Beam(ground + x - v, ground + x + v, .95f, seam);
            _geometry.Beam(ground + z - u, ground + z + u, .95f, seam);
        }

        if (robotic && setup > 0)
        {
            Vector3 start = ground + Vector3.Up * (height + 3);
            float sweep = (phase * .9f) % 1;
            Vector3 cursor = start + u * (sweep * 2 - 1);
            _geometry.Beam(cursor - v, cursor + v, 1.2f * release * setup, Cyan);
            _geometry.Puff(cursor, 7, new Color(62, 187, 255, 0) * release);
        }

        Span<Vector3> corners = [ground - u - v, ground + u - v, ground + u + v, ground - u + v];
        for (int i = 0; i < 4; i++)
        {
            Vector3 a = corners[i];
            Vector3 b = corners[(i + 1) % 4];
            Color panel = robotic ? new Color(33, 58, 76) : new Color(81, 77, 67);
            _geometry.Face(ground - Vector3.Up * .4f, a, b, Color.Lerp(panel, Color.Black, i * .06f));
            _geometry.Beam(a, b, 3 * release, new Color(34, 36, 39));
            _geometry.Beam(a + lift, b + lift, 1.4f * release, robotic ? Cyan : Steel);
            _geometry.Beam(a + lift, Vector3.Lerp(a, b, .16f) + lift, 2.4f, robotic ? Color.White : Brass);
            if (setup > 0)
            {
                if (robotic)
                {
                    Scan(a, b, height + 3, phase + i, release * setup, detail);
                }
                else
                {
                    Scaffold(a, b, (height + 7) * setup * release, phase + i, detail);
                }
            }
        }

        if (!robotic)
        {
            Dust(ground, u, v, phase, detail, release);
        }
    }

    /// <summary>Adds braced steel bays, a work platform and short arcs of welding sparks.</summary>
    private void Scaffold(Vector3 a, Vector3 b, float height, float phase, int detail)
    {
        Vector3 rise = Vector3.Up * height;
        var dark = new Color(43, 48, 52);
        int bays = Math.Clamp((int)(Vector3.Distance(a, b) / 30), 1, 4);
        for (int i = 0; i < bays; i++)
        {
            Vector3 left = Vector3.Lerp(a, b, (float)i / bays);
            Vector3 right = Vector3.Lerp(a, b, (float)(i + 1) / bays);
            _geometry.Beam(left, left + rise, 2.2f, dark);
            _geometry.Beam(left, left + rise, 1, Steel);
            if (height > 6)
            {
                _geometry.Beam(left, right + rise, 1, Steel);
                if (detail > 1)
                {
                    _geometry.Beam(right, left + rise, 1, dark);
                }
            }
        }

        _geometry.Beam(a + rise, b + rise, 2.5f, dark);
        _geometry.Beam(a + rise + Vector3.Up, b + rise + Vector3.Up, 1.1f, Brass);
        if (height > 20)
        {
            _geometry.Beam(a + rise * .5f, b + rise * .5f, 1.4f, Steel);
        }

        Vector3 tip = Vector3.Lerp(a, b, .5f + .44f * MathF.Sin(phase * 2)) + rise;
        float pulse = (.65f + .35f * MathF.Sin(phase * 27)) * Math.Min(1, height / 7);
        _geometry.Puff(tip, 10 * pulse, new Color(116, 188, 255, 0));
        for (int i = 0; i < detail * 3; i++)
        {
            float t = (phase * 2.6f + i * .618f) % 1;
            Vector3 spark = tip + new Vector3(MathF.Sin(i * 5) * 9 * t, 5 * t - 17 * t * t, 0);
            _geometry.Beam(spark, spark + Vector3.Up * (2 - t), 1.5f * pulse, Color.Lerp(Color.White, Brass, t));
        }
    }

    /// <summary>Raises irregular soil ridges and curling roots around the organic cut.</summary>
    private void Grow(Vector3 center, Vector3 u, Vector3 v, float height, float phase, int detail, float release)
    {
        int count = 12 + detail * 4;
        Vector3 previous = center + u;
        for (int i = 1; i <= count; i++)
        {
            float angle = MathF.Tau * i / count;
            Vector3 radial = u * MathF.Cos(angle) + v * MathF.Sin(angle);
            Vector3 next = center + radial * (1 + .11f * MathF.Sin(7 * angle));
            Vector3 ridge = (previous + next) * .5f;
            Vector3 mound = Vector3.Lerp(center, ridge, .72f + .08f * MathF.Sin(i * 5))
                + Vector3.Up * (5 + 2 * MathF.Sin(i * 13)) * release;
            Vector3 innerA = Vector3.Lerp(center, previous, .49f);
            Vector3 innerB = Vector3.Lerp(center, next, .49f);
            var earth = new Color(88, 55, 37);
            _geometry.Face(center, innerA, innerB, earth);
            _geometry.Face(innerA, innerB, mound, new Color(111, 63, 39));
            _geometry.Face(innerA, previous, mound, new Color(93, 52, 33));
            _geometry.Face(previous, next, mound, new Color(122, 76, 46));
            _geometry.Face(mound, next, innerB, new Color(73, 43, 31));
            if (i % 3 == 0)
            {
                Vector3 root = next;
                float length = (height + 11) * (.74f + .22f * MathF.Sin(i)) * release;
                for (int segment = 1; segment <= 6; segment++)
                {
                    float t = segment / 6f;
                    Vector3 end = center + radial * (1 + .06f * MathF.Sin(t * 4) - .18f * t * t)
                        + Vector3.Up * (t * length);
                    end.X += 3 * t * MathF.Sin(t * 7 + phase * 3 + i);
                    _geometry.Beam(root, end, (6 - 5 * t) * release, new Color(100, 39, 25));
                    _geometry.Beam(root, end, (3 - 2 * t) * release, new Color(207, 123, 61));
                    root = end;
                }
            }

            previous = next;
        }

        Dust(center, u, v, phase, detail * 2, release);
    }

    /// <summary>Runs a luminous scan frame with flickering electrical discharges.</summary>
    private void Scan(Vector3 a, Vector3 b, float height, float phase, float strength, int detail)
    {
        Vector3 rise = Vector3.Up * height;
        _geometry.Beam(a, a + rise, 1.2f * strength, new Color(52, 138, 166));
        _geometry.Beam(a + rise, b + rise, 1.7f * strength, Cyan);
        _geometry.Puff(a + rise, 9, new Color(46, 223, 255, 0) * strength);
        float sweep = (phase * .9f) % 1;
        Vector3 tip = Vector3.Lerp(a, b, sweep) + rise;
        _geometry.Puff(tip, 9, new Color(68, 208, 255, 0) * strength);
        Vector3 previous = tip;
        for (int i = 1; i <= 3 * detail; i++)
        {
            float t = i / (3f * detail);
            Vector3 next = Vector3.Lerp(tip, tip - rise * .8f, t);
            next.X += MathF.Sin(i * 19.3f + MathF.Floor(phase * 19)) * 4;
            _geometry.Beam(previous, next, strength, Color.Lerp(Color.White, Cyan, t));
            previous = next;
        }
    }

    /// <summary>Drifts staggered soil particles away from the contact line.</summary>
    private void Dust(Vector3 center, Vector3 u, Vector3 v, float phase, int detail, float opacity)
    {
        for (int i = 0; i < 6 * detail; i++)
        {
            float t = (phase * .82f + i * .72f) % 1;
            float angle = i * 2.4f;
            Vector3 radial = u * MathF.Cos(angle) + v * MathF.Sin(angle);
            Vector3 point = center + radial * (1 + .15f * t) + Vector3.Up * (t * 13);
            _geometry.Puff(point, 5 + t * 10, new Color(180, 138, 94) * (opacity * .67f * (1 - t)));
        }
    }

}
