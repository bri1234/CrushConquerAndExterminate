using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Map;
using GameCoreLib.Render;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks construction timing without a graphics device or sprite archive.</summary>
public sealed class ConstructionStageTests
{
    /// <summary>Reserves separate intervals for the foundation, walls, roof and machinery.</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(.1f, 0, 0)]
    [InlineData(.45f, .375f, 0)]
    [InlineData(.8f, .75f, 0)]
    [InlineData(.95f, 1, 0)]
    [InlineData(.975f, 1, .5f)]
    [InlineData(1, 1, 1)]
    public void StagesUseCalibratedHeight(float progress, float height, float motion)
    {
        var stage = new ConstructionStage(progress);
        var bounds = new ModelCalibration(2, 0, 0, 80, 60, 42, -4, 76);
        Assert.Equal(height, stage.HeightFraction, 5);
        Assert.Equal(-4 + height * 80, stage.Cut(bounds), 4);
        Assert.Equal(motion, stage.Motion, 5);
    }

    /// <summary>All mobile headquarters and rigs deploy according to their own clock.</summary>
    [Theory]
    [InlineData(72)]
    [InlineData(73)]
    [InlineData(74)]
    [InlineData(87)]
    [InlineData(88)]
    [InlineData(89)]
    public void DeploymentUsesTransformationDuration(int id)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(id);
        var structure = StructureFactory.Create(definition, FixedVector2.Zero, 0);
        structure.EnterState(StructureState.Transforming, Fixed64.FromInt32(1));
        int duration = definition.TransformationAnimation!.DurationTicks;
        for (int tick = 0; tick < duration; tick++)
        {
            Assert.Equal((float)tick / duration, ConstructionStage.From(structure).Progress);
            StructureLifecycle.Advance(structure);
        }

        Assert.Equal(StructureState.Operational, structure.State);
        Assert.Equal(ConstructionStage.Complete, ConstructionStage.From(structure));
    }

    /// <summary>A partially completed building starts dismantling at its current elevation.</summary>
    [Fact]
    public void PartialRecyclingDoesNotJump()
    {
        var map = new GameMap(32, 32);
        var structure = StructureFactory.Create(BuildingDefinitionCatalog.Get(78), FixedVector2.FromPixels(320, 320), 0);
        map.AddEntity(structure);
        structure.EnterState(StructureState.Constructing, Fixed64.FromRaw(Fixed64.OneRaw / 2));
        var halfway = ConstructionStage.From(structure);
        new BuildingSystem(map).StartRecycling(structure.Id);
        Assert.Equal(halfway, ConstructionStage.From(structure));
        StructureLifecycle.Advance(structure);
        Assert.True(ConstructionStage.From(structure).HeightFraction < halfway.HeightFraction);
    }
}
