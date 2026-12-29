using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks alignment independently of the graphics device and local game data.</summary>
public sealed class ModelAlignmentTests
{
    /// <summary>Projects the anchor and each compass direction into screen coordinates.</summary>
    [Fact]
    public void GroundAndHeadingRoundTrip()
    {
        Vector2 anchor = new(167, -138);
        Assert.True(Vector2.Distance(anchor, ModelAlignment.Project(ModelAlignment.Ground(anchor))) < 0.001f);
        for (int angle = 0; angle < 256; angle++)
        {
            float radians = angle * MathF.Tau / 256;
            Vector2 expected = new(MathF.Sin(radians), -MathF.Cos(radians));
            Vector3 forward = Vector3.Transform(Vector3.UnitZ, Matrix.CreateRotationY(ModelAlignment.Yaw((byte)angle)));
            Assert.True(Vector2.Distance(expected, Vector2.Normalize(ModelAlignment.Project(forward))) < 0.001f);
        }
    }

    /// <summary>Uses the smallest geometry for distant units and increases detail with zoom.</summary>
    [Theory]
    [InlineData(12, 2)]
    [InlineData(47.9f, 2)]
    [InlineData(48, 1)]
    [InlineData(107.9f, 1)]
    [InlineData(108, 0)]
    public void DetailTracksScreenSize(float diameter, int expected)
    {
        var unit = UnitFactory.Create(UnitDefinitionCatalog.Get(54), FixedVector2.Zero, 0, Guid.NewGuid(), 0);
        Assert.Equal(expected, ModelCache.DetailLevel(unit, diameter));
    }

    /// <summary>Buildings, towers and walls keep their most detailed mesh at every zoom.</summary>
    [Theory]
    [InlineData(72)]
    [InlineData(103)]
    [InlineData(115)]
    public void StructuresAlwaysUseFullDetail(int id)
    {
        var structure = StructureFactory.Create(BuildingDefinitionCatalog.Get(id), FixedVector2.Zero, 0);
        Assert.Equal(0, ModelCache.DetailLevel(structure, 12));
        Assert.Equal(0, ModelCache.DetailLevel(structure, 64));
        Assert.Equal(0, ModelCache.DetailLevel(structure, 128));
    }
}
