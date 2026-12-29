using GameApp.GameScreen;
using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameApp.Tests;

/// <summary>Checks that repair indicators follow actual work on visible structures.</summary>
public sealed class BuildingRepairOverlayTests
{
    /// <summary>Stacked technicians share a marker until the target is full or work runs out.</summary>
    [Theory]
    [InlineData(72)]
    [InlineData(103)]
    public void TechnicianMarkerFollowsWorkAndVisibility(int definitionId)
    {
        var overlay = new BuildingRepairOverlay();
        var map = new GameMap(32, 32);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var position = FixedVector2.FromPixels(320, 320);
        StructureEntity target = definition.Family == BuildingFamily.Tower
            ? new Tower(position, definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId, (TowerKind)0)
            : new Building(position, definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        map.AddEntity(target);
        target.ApplyDamage(100);
        Assert.Empty(overlay.Collect(map, null));

        target.StartRepairOperation(1);
        target.StartRepairOperation(1);
        Assert.Empty(overlay.Collect(map, new HashSet<Guid>()));
        Assert.Equal(EntitySelectionHitTester.GetWorldBounds(target),
            Assert.Single(overlay.Collect(map, new HashSet<Guid> { target.Id })));

        target.RestoreHitPoints(100);
        Assert.Empty(overlay.Collect(map, null));
        target.ApplyDamage(100);
        Assert.Single(overlay.Collect(map, null));
        target.RestoreRepairOperations([]);
        Assert.Empty(overlay.Collect(map, null));

        target.StartRepairOperation(1);
        target.ApplyDamage(target.HitPoints);
        Assert.Empty(overlay.Collect(map, null));
    }

    /// <summary>A repair vehicle has to reach the building and aim before the wrench appears.</summary>
    [Fact]
    public void VehicleMarkerFollowsActiveRepair()
    {
        var overlay = new BuildingRepairOverlay();
        var map = new GameMap(32, 32);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(72);
        var target = new Building(FixedVector2.FromPixels(320, 320), definition.MaximumHitPoints,
            1, definition.Id, definition.SpriteId);
        map.AddEntity(target);
        target.ApplyDamage(500);

        var configuration = new PrototypeConfiguration(PrototypeChassisResolver.GetChassisSize(133), 6);
        MobileEntity repairer = UnitFactory.Create(UnitDefinitionCatalog.Get(133),
            FixedVector2.FromPixels(240, 336), 1, Guid.NewGuid(), 0, configuration.ToConfigurationWord());
        map.AddEntity(repairer);
        repairer.AssignAction(UnitActionKind.RepairUnit, target.Id, target.Position);
        Assert.Empty(overlay.Collect(map, null));

        var repairs = new PrototypeRepairSystem(map);
        int before = target.HitPoints;
        for (int tick = 0; tick < 64 && target.HitPoints == before; tick++)
        {
            repairs.AdvanceTick();
        }

        Assert.True(target.HitPoints > before);
        Assert.Single(overlay.Collect(map, null));
        repairer.CancelActionAndMovement();
        Assert.Empty(overlay.Collect(map, null));
    }
}
