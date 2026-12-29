using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Render;

/// <summary>One reversible construction timeline for the mesh, its shadow and the work site.</summary>
internal readonly record struct ConstructionStage(float Progress)
{
    internal static readonly ConstructionStage Complete = new(1);

    /// <summary>Deployment starts with full hit points and uses its own clock.</summary>
    internal static ConstructionStage From(GameEntity entity)
    {
        if (entity is not StructureEntity structure)
        {
            return Complete;
        }

        if (structure.State == StructureState.Transforming)
        {
            var deployment = BuildingDefinitionCatalog.Get(structure.DefinitionId).TransformationAnimation!;
            return new(Math.Min(1, (float)structure.StateElapsedTicks / deployment.DurationTicks));
        }

        return structure.State is StructureState.Constructing or StructureState.Recycling
            ? new(structure.ConstructionProgress.ToSingle())
            : Complete;
    }

    /// <summary>Reserves the first tenth for the site, then reveals walls, roof and attachments.</summary>
    internal float HeightFraction => Progress switch
    {
        < .1f => 0,
        < .8f => (Progress - .1f) / .7f * .75f,
        < .95f => .75f + (Progress - .8f) / .15f * .25f,
        _ => 1,
    };

    /// <summary>Fades in operating machinery during the last five percent of construction.</summary>
    internal float Motion => MathHelper.SmoothStep(0, 1, (Progress - .95f) / .05f);

    /// <summary>Maps the cut to the full-detail mesh's elevation above the ground.</summary>
    internal float Cut(ModelCalibration model) => MathHelper.Lerp(model.Bottom, model.Top, HeightFraction);

    /// <summary>Packs the cut, faction, edge intensity and a camera-independent wave coordinate.</summary>
    internal Vector4 ShaderParameters(ModelMesh model, Vector3 origin)
    {
        if (Progress >= .95f)
        {
            return Vector4.Zero;
        }

        float intensity = Math.Clamp(Math.Min(Progress - .1f, .95f - Progress) * 15, 0, 1);
        float cut = Progress < .1f ? model.Calibration.Bottom - 1 : Cut(model.Calibration);
        float style = model.Faction switch
        {
            GameSpriteFaction.Ashborn => 2,
            GameSpriteFaction.Mechanoids => 3,
            _ => 1,
        };
        return new Vector4(cut, style, intensity, origin.X * .17f + origin.Z * .12f);
    }
}
