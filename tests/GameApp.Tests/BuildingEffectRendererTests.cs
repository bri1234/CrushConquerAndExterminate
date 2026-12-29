using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using SharpGLTF.Schema2;
using Xunit;

namespace GameApp.Tests;

/// <summary>Checks operating effects against the packaged building models without a graphics device.</summary>
public sealed class BuildingEffectRendererTests
{
    /// <summary>Each animated building emits visible geometry during its active phase.</summary>
    [Theory]
    [InlineData(73)]
    [InlineData(75)]
    [InlineData(77)]
    [InlineData(80)]
    [InlineData(81)]
    [InlineData(82)]
    [InlineData(84)]
    [InlineData(86)]
    [InlineData(90)]
    [InlineData(91)]
    [InlineData(97)]
    [InlineData(100)]
    [InlineData(101)]
    public void OperatingBuildingEmitsEffects(int id)
    {
        Assert.True(EmitsEffects(CreateBuilding(id)));
    }

    /// <summary>Welding requires both an active tool and a visible vehicle under repair.</summary>
    [Theory]
    [InlineData(96)]
    [InlineData(98)]
    public void WeldingRequiresActiveRepairAndVehicle(int id)
    {
        Building building = CreateBuilding(id);
        Assert.False(EmitsEffects(building, Vector3.Zero));

        building.SetRepairingVehicle(true);
        Assert.False(EmitsEffects(building));
        Assert.True(EmitsEffects(building, Vector3.Zero));

        building.SetRepairingVehicle(false);
        Assert.False(EmitsEffects(building, Vector3.Zero));
    }

    /// <summary>Building and dismantling animations never carry operating effects.</summary>
    [Theory]
    [InlineData(StructureState.Transforming)]
    [InlineData(StructureState.Constructing)]
    [InlineData(StructureState.Recycling)]
    [InlineData(StructureState.Destroying)]
    public void InactiveBuildingsStayQuiet(StructureState state)
    {
        Building building = CreateBuilding(86);
        building.EnterState(state, Fixed64.Zero);
        Assert.False(EmitsEffects(building));
    }

    /// <summary>Critical damage dims the effect and lethal damage stops it immediately.</summary>
    [Fact]
    public void DamageReducesActivity()
    {
        Building building = CreateBuilding(86);
        Assert.Equal(1f, BuildingEffectRenderer.Strength(building));
        building.ApplyDamage(building.HitPoints - 1);
        Assert.InRange(BuildingEffectRenderer.Strength(building), .01f, .99f);
        building.ApplyDamage(1);
        Assert.False(EmitsEffects(building));
    }

    /// <summary>The same presentation time always produces the same phase for a given machine.</summary>
    [Fact]
    public void PausedMachinesKeepIndividualPhases()
    {
        Guid first = new(77, 0, 0, new byte[8]);
        Guid second = new(78, 0, 0, new byte[8]);
        float phase = BuildingEffectRenderer.LocalTime(first, 5);
        Assert.NotEqual(phase, BuildingEffectRenderer.LocalTime(second, 5));
        Assert.Equal(phase, BuildingEffectRenderer.LocalTime(first, 5));
        Assert.Equal(phase + 1, BuildingEffectRenderer.LocalTime(first, 6), 4);
    }

    /// <summary>Creates a completed building from its gameplay definition.</summary>
    private static Building CreateBuilding(int id) =>
        (Building)StructureFactory.Create(BuildingDefinitionCatalog.Get(id), FixedVector2.Zero, 1);

    /// <summary>Samples the model and collects geometry before the GPU upload.</summary>
    private static bool EmitsEffects(Building building, Vector3? vehicle = null)
    {
        const float time = .1f;
        string root = Path.Combine(AppContext.BaseDirectory, "Assets3D");
        string name = $"{ModelCatalog.Name(building.DefinitionId)}_LOD0.glb";
        var pose = new ModelPose(ModelRoot.Load(Directory.GetFiles(root, name, SearchOption.AllDirectories).Single()));
        pose.Update(building, time, null);

        using var geometry = new ModelGeometry();
        var effects = new BuildingEffectRenderer(geometry, pose, Matrix.Identity, time, GraphicsQuality.Medium);
        effects.Add(building, vehicle);
        return !geometry.IsEmpty;
    }
}
