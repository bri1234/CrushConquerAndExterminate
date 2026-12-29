using GameCoreLib.Combat.Destruction;
using GameCoreLib.Entity;
using GameCoreLib.Enums;

namespace GameCoreLib.Render;

/// <summary>Samples the simulation-owned death clock without retaining renderer timers.</summary>
internal readonly record struct DestructionStage(float Progress, Matrix Transform, float Scorch)
{
    /// <summary>Reserves a negative material mode for burning and ground clipping.</summary>
    internal Vector4 Surface => new(0, -1, Scorch, 0);

    /// <summary>Tips infantry about the feet, collapses structures and rolls falling aircraft.</summary>
    internal static DestructionStage? From(GameEntity entity, ModelCalibration bounds)
    {
        if (entity is FallingAircraftWreckEntity wreck)
        {
            float t = wreck.IsInAftermath
                ? 1 - wreck.AftermathTicksRemaining / (float)FallingAircraftWreckEntity.AftermathDurationTicks : 0;
            float roll = wreck.HasLanded ? .91f : .91f + wreck.HeightInPixels * .024f;
            Matrix crash = Matrix.CreateRotationZ(roll) * Matrix.CreateRotationX(.34f)
                * Matrix.CreateTranslation(0, -bounds.Top * t, 0);
            return new(t, crash, .56f + t * .44f);
        }

        if (entity is not DamageableEntity dead || dead.DestructionPhase == DestructionPhase.None &&
            entity is not StructureEntity { State: StructureState.Destroying })
        {
            return null;
        }

        int duration = dead.DestructionPhase switch
        {
            DestructionPhase.InfantryBurning => DestructionSystem.BurningStepCount * DestructionSystem.BurningStepDurationTicks,
            DestructionPhase.InfantryDeath when dead is Infantry soldier =>
                DestructionDefinitionCatalog.Get(soldier.DefinitionId).VisualDurationTicks,
            DestructionPhase.StructureDeath when dead.DestructionEventTicks.Count > 0 =>
                DestructionSystem.BuildingLastEventTick + 1,
            DestructionPhase.StructureDeath => DestructionSystem.CommonStructureDurationTicks,
            _ => DestructionSystem.GroundUnitDurationTicks,
        };
        float age = Math.Clamp(dead.DestructionElapsedTicks / (float)Math.Max(1, duration - 1), 0, 1);
        float fall = age * age;
        if (dead is Infantry)
        {
            bool burning = dead.DestructionPhase == DestructionPhase.InfantryBurning;
            float tip = burning ? MathF.Sin(age * 19) * .28f : MathHelper.SmoothStep(0, 1.53f, age);
            return new(age, Matrix.CreateRotationX(tip), burning ? .62f : age * .43f);
        }

        bool building = dead is StructureEntity;
        float tilt = building ? .15f * fall : -.52f * age;
        float sink = (bounds.Top + 2) * (building ? fall : fall * .85f);
        Matrix drop = Matrix.CreateRotationZ(tilt) * Matrix.CreateTranslation(0, -sink, 0);
        return new(age, drop, Math.Min(1, age * 1.75f));
    }

    /// <summary>Pushes a low dust front outward as the body strikes the ground.</summary>
    internal void AddDust(ModelGeometry mesh, Vector3 center, ModelCalibration bounds, GraphicsQuality quality)
    {
        float t = Progress;
        float density = 4 * t * (1 - t);
        int count = quality switch { GraphicsQuality.Low => 4, GraphicsQuality.High => 16, _ => 8 };
        for (int i = 0; i < count; i++)
        {
            (float s, float c) = MathF.SinCos(i * 2.4f);
            Vector3 offset = new Vector3(c * bounds.ShadowWidth, 0,
                s * bounds.ShadowHeight / ModelAlignment.SinElevation) * (.28f + t * .38f);
            float height = t * (6 + i % 5 * 3);
            float radius = Math.Clamp(bounds.Diameter * .18f, 6, 32) * (.65f + t);
            mesh.Puff(center + offset + Vector3.Up * height, radius, new Color(157, 125, 99) * (density * .72f));
        }
    }

    /// <summary>Scatters separate rigid parts along repeatable ballistic paths.</summary>
    internal Matrix Part(int index, float size)
    {
        if (Progress <= 0)
        {
            return Matrix.Identity;
        }

        float t = Progress;
        float arc = 4 * t * (1 - t);
        (float x, float z) = MathF.SinCos((index + 1) * 2.4f);
        return Matrix.CreateRotationY(x * t * .45f) *
            Matrix.CreateTranslation(new Vector3(x * t, arc * .64f, z * t) * (size * .31f));
    }
}
