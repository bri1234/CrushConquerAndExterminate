using GameCoreLib.Entity;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Renders neutral scenery and the diagnostic mesh for missing assets.</summary>
internal static class MapObjects
{
    /// <summary>Builds a recessed vault with two independently retractable armored doors.</summary>
    internal static void Bunker(ModelGeometry mesh, TechBunker bunker, Vector3 center)
    {
        Vector3 u = Vector3.Right;
        Vector3 h = Vector3.Up;
        Vector3 v = Vector3.Backward;
        Color plate = new(115, 124, 112);
        Color rim = new(79, 83, 75);
        mesh.Box(center, u * 31, h * 2, v * 26, rim);
        mesh.Box(center + h * 2, u * 24, h, v * 21, new Color(28, 33, 38));
        for (int i = -1; i <= 1; i += 2)
        {
            Vector3 side = center + u * (i * 27);
            mesh.Box(side + h * 4, u * 4, h * 4, v * 25, plate);
            Vector3 door = center + u * (i * (bunker.IsOpened ? 20 : 11.6f)) + h * 5;
            float width = bunker.IsOpened ? 3 : 11.5f;
            mesh.Box(door, u * width, h * 2, v * 21, rim);
            for (int j = -2; j <= 2; j++)
            {
                mesh.Box(door + h * 2 + v * (8 * j), u * (width - 1), h, v * 3.5f, plate);
            }

            for (int z = -22; z <= 22; z += 44)
            {
                Vector3 light = side + h * 9 + v * z;
                mesh.Box(light, u * 2, h, v * 2, bunker.IsOpened ? Color.LimeGreen : Color.Gold);
                mesh.Puff(light, 7, bunker.IsOpened ? new Color(45, 205, 95, 0) : new Color(243, 145, 22, 0));
            }
        }
    }

    /// <summary>Marks an unavailable definition without hiding the unit or its team.</summary>
    internal static void Missing(ModelGeometry mesh, Vector3 point, Color team)
    {
        Vector3 x = Vector3.Right * 10;
        Vector3 y = Vector3.Up * 10;
        Vector3 z = Vector3.Backward * 10;
        mesh.Box(point + y, x, y, z, Color.Magenta);
        mesh.Box(point + y * 2, x * .7f, y * .12f, z * .7f, team.A == 0 ? Color.Black : team);
        mesh.Box(point + y, x * 1.03f, y * .25f, z * 1.03f, Color.Black);
    }

    /// <summary>Paints exposed oil, craters and scorched foundations below ground units.</summary>
    internal static void Surface(SpriteBatch batch, Texture2D atlas, GameEntity entity, Vector2 center, float seconds)
    {
        if (entity is OilPatch oil)
        {
            if (oil.IsOccupied)
            {
                return;
            }

            bool dry = !oil.IsOilUnlimited && oil.OilContent == 0;
            if (dry)
            {
                Stamp(Vector2.Zero, 78, 51, new Color(58, 42, 30), ParticleAtlas.Cloud);
            }
            else
            {
                Stamp(Vector2.Zero, 78, 51, Color.White, SurfaceAtlas.Oil);

                for (int i = 0; i < 4; i++)
                {
                    float t = (seconds * .46f + i * .31f) % 1;
                    Vector2 offset = new(MathF.Sin(i * 4) * 13, MathF.Cos(i * 5) * 7);
                    Stamp(offset, 4 + t * 19, 2 + t * 9, new Color(182, 224, 240) * (1 - t), SurfaceAtlas.Ripple);
                }
            }

            return;
        }

        bool crater = entity is GroundDecalEntity { CraterSequence: not null };
        float size = crater ? 21 + entity.AnimationIndex % 4 * 6 : 79;
        Stamp(Vector2.UnitY * 2, size, size * .62f, new Color(194, 147, 104) * .59f, ParticleAtlas.Cloud);
        Stamp(Vector2.Zero, size, size * .62f, new Color(30, 21, 17) * .86f, ParticleAtlas.Cloud);
        Stamp(Vector2.Zero, size * .87f, size * .49f, Color.Black * .82f, ParticleAtlas.Glow);

        void Stamp(Vector2 offset, float w, float h, Color tint, Rectangle source) =>
            batch.Draw(atlas, center + offset, source, tint, 0, source.Size.ToVector2() * .5f,
                new Vector2(w / source.Width, h / source.Height),
                SpriteEffects.None, 0);
    }
}
