using GameCoreLib.Buildings;
using GameCoreLib.Combat.Destruction;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Exercises the actual death clocks and the final ground clip.</summary>
public sealed class DestructionStageTests
{
    private static readonly ModelCalibration Bounds = new(1, 0, 0, 50, 40, 20, 0, 50);

    /// <summary>A collapsing building keeps its model until the last explosion.</summary>
    [Fact]
    public void BuildingSinksOnTheExplosionSchedule()
    {
        var building = StructureFactory.Create(BuildingDefinitionCatalog.Get(72), FixedVector2.Zero, 0);
        Assert.Null(DestructionStage.From(building, Bounds));
        building.ApplyDamage(building.HitPoints);
        building.State = StructureState.Destroying;
        building.SetDestructionEventTicks([2, 5, 6, 8, 14, 17, 26, 29]);
        building.EnterDestructionPhase(DestructionPhase.StructureDeath);
        Assert.Single(EntityRenderer.PrepareGroundItems([building], []));
        for (int i = 0; i < DestructionSystem.BuildingLastEventTick; i++)
        {
            building.AdvanceDestructionTick();
        }

        var end = DestructionStage.From(building, Bounds)!.Value;
        Assert.Equal(1, end.Progress);
        Assert.True(end.Transform.M42 < -Bounds.Top);
    }

    /// <summary>Infantry falls about its feet before removal.</summary>
    [Fact]
    public void InfantryFallsInPlace()
    {
        var unit = new Infantry(FixedVector2.Zero, 10, 0, 6, 212);
        unit.ApplyDamage(10);
        unit.EnterDestructionPhase(DestructionPhase.InfantryDeath);
        for (int i = 1; i < DestructionDefinitionCatalog.Get(6).VisualDurationTicks; i++)
        {
            unit.AdvanceDestructionTick();
        }

        var stage = DestructionStage.From(unit, Bounds)!.Value;
        Assert.True(stage.Transform.M22 < .1f);
        Assert.Equal(0, stage.Transform.M42);
    }
}
