using GameCoreLib.Entity;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Render;

/// <summary>Builds the interchangeable upper assembly on each of the nine bare chassis.</summary>
internal static class PrototypeMount
{
    /// <summary>Follows the independent weapon heading, recoil and firing pulse.</summary>
    internal static void Add(ModelGeometry mesh, MobileEntity unit, ModelCalibration bounds, Vector3 origin,
        Color team, ModelAnimationController motion, float seconds)
    {
        if (!PrototypeRuntimeResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
            out var configuration, out var weapon))
        {
            return;
        }

        int index = configuration.WeaponIndex;
        int family = index / 3;
        float size = configuration.ChassisSize switch
        {
            PrototypeChassisSize.Small => 6,
            PrototypeChassisSize.Medium => 8,
            _ => 10,
        };
        bool fixedMount = family is 0 or 1 or 2 or 3 or 8 or 10;
        byte heading = fixedMount ? unit.BodyAngle : unit.SecondarySprite?.Angle ?? unit.BodyAngle;
        float yaw = ModelAlignment.Yaw(heading) + (family == 3 ? seconds * 2.4f : 0);
        Matrix rotation = Matrix.CreateRotationY(yaw);
        Vector3 u = rotation.Right * size;
        Vector3 v = rotation.Backward * size;
        Vector3 h = Vector3.Up * size;
        Vector3 pivot = origin + Vector3.Up * bounds.Top;
        Color plate = (index % 3) switch
        {
            1 => new Color(166, 113, 73),
            2 => new Color(114, 152, 163),
            _ => new Color(131, 135, 111),
        };
        Color trim = Color.Lerp(plate, team.A == 0 ? Color.Gold : team, .68f);
        Color steel = new(65, 73, 78);
        Color lamp = index switch
        {
            19 or 25 => Color.GreenYellow,
            23 or 30 or 31 or 32 => Color.OrangeRed,
            _ => Color.Cyan,
        };
        Vector3 top = pivot + h * .55f;
        Armor(mesh, pivot - .28f * h, u * 1.08f, v, h * .59f, steel, plate, .9f);
        Armor(mesh, pivot + h * .11f, u, v, h * .91f, plate, trim, index % 3 == 1 ? .53f : .74f);
        mesh.Box(top + .5f * h, u * .37f, h * .07f, v * .36f, steel);
        for (int i = -1; i <= 1; i++)
        {
            mesh.Box(top + .58f * h + v * (i * .18f), u * .29f, h * .04f, v * .04f, plate);
        }

        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 side = top + u * (.83f * sign);
            if (index % 3 == 1)
            {
                Vector3 tip = side + h * .92f - v * .44f + u * (.23f * sign);
                mesh.Face(side + v * .31f, side - v * .35f, tip, Color.Wheat);
                mesh.Face(side + v * .31f, side - u * (.38f * sign), tip, Color.BurlyWood);
            }
            else
            {
                mesh.Box(side, u * .14f, h * .21f, v * .55f, steel);
                mesh.Box(side + h * .21f, u * .13f, h * .06f, v * .42f, index % 3 == 2 ? lamp : plate);
            }
        }

        if (index == 20)
        {
            PlasmaEmitter(mesh, top, u, v, h, plate, steel, motion, seconds);
            return;
        }

        switch (family)
        {
            case 0:
            case 1:
                float capacity = family == 0 ? 1 : 1.55f;
                Armor(mesh, top - h * .61f, u * 1.35f, v * capacity, h * 1.5f, plate, trim, .84f);
                for (int hatch = -1; hatch <= 1; hatch += 2)
                {
                    Vector3 roof = top + h * .92f + u * (.47f * hatch);
                    mesh.Box(roof, u * .38f, h * .06f, v * (.6f * capacity), steel);
                    mesh.Box(roof + h * .07f, u * .31f, h * .05f, v * (.49f * capacity), plate);
                }
                for (int i = -1; i <= 1; i++)
                {
                    mesh.Box(top + u * i * .65f + v * capacity, u * .21f, h * .15f, v * .07f, steel);
                }
                return;
            case 2:
                mesh.Box(top + h * .61f, u * .6f, h * .1f, v * .18f, Color.White);
                mesh.Box(top + h * .62f, u * .18f, h * .1f, v * .6f, Color.White);
                return;
            case 3:
            case 8:
            case 10:
                mesh.Box(top + h, u * .15f, h, v * .15f, steel);
                Vector3 hub = top + h * 1.65f;
                Vector3 previous = Vector3.Zero;
                for (int i = 0; i <= 8; i++)
                {
                    float angle = i * MathF.PI / 4;
                    Vector3 rim = family == 3 ? u * 1.3f : u;
                    Vector3 end = hub + rim * MathF.Cos(angle) + (family == 3 ? h : v) * MathF.Sin(angle)
                        + (family == 3 ? v * .5f : -h * .55f);
                    if (i > 0)
                    {
                        if (family == 3)
                        {
                            mesh.Face(hub, end, previous, i % 2 == 0 ? plate : steel);
                        }
                        mesh.Beam(previous, end, 1.5f, family == 10 ? trim : Color.LightSteelBlue);
                    }

                    previous = end;
                    mesh.Beam(hub, end, size * .21f, plate);
                    mesh.Puff(end, 2.4f, lamp);
                }
                mesh.Puff(hub, size, lamp);
                return;
        }

        int barrels = family is 5 or 9 ? 2 : 1;
        float length = family == 4 ? 2.75f : 1.85f;
        Vector3 forward = v + h * (family is 4 or 5 ? .32f : .03f);
        for (int i = 0; i < barrels; i++)
        {
            Vector3 root = top + u * (i - (barrels - 1) * .5f) + v * (.55f - motion.Recoil * .4f);
            Vector3 tip = root + forward * length;
            float radius = family == 5 ? .33f : .19f;
            mesh.Box((root + tip) * .5f, u * radius, h * radius, forward * (length / 2), steel);
            mesh.Box(root + forward * .49f, u * (radius + .1f), h * (radius + .1f), forward * .51f, trim);
            mesh.Box(tip, u * (radius + .08f), h * (radius + .08f), forward * .22f, plate);
            mesh.Box(tip + forward * .23f, u * radius, h * radius, forward * .025f, Color.Black);
            if (family >= 6)
            {
                mesh.Puff(tip + forward * .26f, size * .5f, lamp);
            }
            if (weapon.WeaponId.HasValue && motion.Flash > 0)
            {
                mesh.Puff(tip + forward * .45f, size * 1.4f, new Color(255, 164, 40, 0) * motion.Flash);
            }
        }
    }

    /// <summary>Builds a forked electromagnetic accelerator around a floating blue discharge.</summary>
    private static void PlasmaEmitter(ModelGeometry mesh, Vector3 top, Vector3 u, Vector3 v, Vector3 h,
        Color plate, Color steel, ModelAnimationController motion, float seconds)
    {
        float size = h.Length();
        Vector3 hub = top + h * .53f + v * (.38f - motion.Recoil * .25f);
        Vector3 core = hub + v * 1.82f;
        Color ceramic = new(204, 221, 235);
        Color blue = new(62, 189, 255);
        mesh.Beam(hub - v * .75f, hub + v * .83f, size * .72f, steel);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Vector3 elbow = hub + u * (1.1f * sign) + v * .91f;
            Vector3 tip = core + u * (.56f * sign) + h * .14f;
            mesh.Beam(hub + u * (.48f * sign), elbow, size * .34f, plate);
            mesh.Beam(elbow, tip, size * .27f, ceramic);
            mesh.Box(tip, u * .13f, h * .24f, v * .23f, steel);
            mesh.Beam(tip, core, size * .09f, blue);
        }

        float pulse = .9f + .1f * MathF.Sin(seconds * 8) + motion.Flash;
        mesh.Puff(core, size * pulse, new Color(34, 128, 255, 0));
        mesh.Puff(core, size * .52f * pulse, new Color(203, 250, 255, 0));
    }

    /// <summary>Builds sloped armor plates with a darker skirt and lit top panel.</summary>
    private static void Armor(ModelGeometry mesh, Vector3 center, Vector3 u, Vector3 v, Vector3 lift,
        Color plate, Color roof, float taper)
    {
        Vector3 previous = u;
        Vector3 top = center + lift;
        for (int i = 1; i <= 8; i++)
        {
            (float s, float c) = MathF.SinCos(i * MathF.PI / 4);
            Vector3 next = (u * c + v * s) * (i % 2 == 0 ? 1 : 1.21f);
            Vector3 a = top + previous * taper;
            Vector3 b = top + next * taper;
            float intensity = .7f + .27f * Vector3.Dot(Vector3.Normalize(next + previous),
                new Vector3(-.84f, 0, .54f));
            Color shade = Color.Lerp(Color.Black, plate, intensity);
            mesh.Face(center + previous, center + next, b, shade);
            mesh.Face(center + previous, a, b, shade);
            mesh.Face(top, a, b, roof);
            previous = next;
        }
    }
}
