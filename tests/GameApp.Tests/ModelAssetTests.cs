using System.Text.Json;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using SharpGLTF.Schema2;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies the packaged model catalog and simulation-driven GLB animation.</summary>
public sealed class ModelAssetTests
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Assets3D");

    /// <summary>Checks that all models and all three detail levels ship with the game.</summary>
    [Fact]
    public void ManifestMatchesSimulationDefinitions()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "models.json")));
        var names = new HashSet<string>();
        foreach (var entry in manifest.RootElement.EnumerateArray())
        {
            Assert.True(names.Add(entry.GetProperty("name").GetString()!));
            var calibration = entry.GetProperty("calibration").Deserialize<ModelCalibration>(JsonSerializerOptions.Web);
            Assert.NotNull(calibration);
            Assert.True(calibration.IsValid, entry.GetProperty("name").GetString());
            var lods = entry.GetProperty("lods");
            Assert.Equal(3, lods.GetArrayLength());
            foreach (var path in lods.EnumerateArray())
            {
                Assert.True(File.Exists(Path.Combine(Root, path.GetString()!)));
            }
        }

        for (int id = 0; id <= 155; id++)
        {
            if (ModelCatalog.Name(id) is string name)
            {
                Assert.True(UnitDefinitionCatalog.TryGet(id, out _) || BuildingDefinitionCatalog.TryGet(id, out _));
                Assert.True(names.Remove(name), name);
            }
        }

        Assert.Empty(names);
        Assert.Null(ModelCatalog.Name(-1));
    }

    /// <summary>Checks that each producible model uses its English name and chassis size.</summary>
    [Fact]
    public void ModelNamesMatchEnglishProductionNames()
    {
        foreach (ProductionDefinition product in ProductionDefinitionCatalog.All)
        {
            string expected = product.Kind == ProductionProductKind.Prototype
                ? $"{product.Faction}{product.DisplayName}Chassis"
                : product.DisplayName.Replace(" ", "").Replace("-", "");

            Assert.Equal(expected, ModelCatalog.Name(product.DefinitionId));
        }
    }

    /// <summary>Checks the direction of bank across the heading wrap and leveling on a straight leg.</summary>
    [Theory]
    [InlineData(252, 4, 1)]
    [InlineData(4, 252, -1)]
    public void AircraftBanksIntoTurns(byte start, byte end, int direction)
    {
        var plane = (Aircraft)UnitFactory.Create(UnitDefinitionCatalog.Get(127), FixedVector2.Zero, 0, Guid.NewGuid(), 0);
        var animation = new ModelAnimationController();
        plane.EnterFlightState(AircraftFlightState.Flying);
        plane.ApplyRotation(start);
        animation.Advance(plane, 10, 0);
        plane.ApplyRotation(end);
        animation.Advance(plane, 10, .05f);
        Assert.InRange(direction * animation.Bank, .15f, .55f);
        animation.Advance(plane, 10, .45f);
        Assert.InRange(Math.Abs(animation.Bank), 0, .03f);
    }

    /// <summary>Moves the tracks only while driving and aims the mount independently of the hull.</summary>
    [Fact]
    public void TankTracksAndTurretFollowGameState()
    {
        ModelRoot model = ModelRoot.Load(Directory.GetFiles(Root, "ViperTank_LOD0.glb",
            SearchOption.AllDirectories).Single());
        var pose = new ModelPose(model);
        MobileEntity tank = UnitFactory.Create(UnitDefinitionCatalog.Get(54), FixedVector2.Zero, 0, Guid.NewGuid(), 0);
        int mount = model.LogicalNodes.Single(node => node.Name == "Mount").LogicalIndex;
        int track = model.LogicalNodes.First(node => node.Name.StartsWith("Shoe_", StringComparison.Ordinal)).LogicalIndex;
        var animation = new ModelAnimationController();
        animation.Advance(tank, 10, 0);
        pose.Update(tank, 0, animation);
        Matrix rest = pose[track];
        tank.SecondarySprite!.Angle = 64;
        animation.Advance(tank, 10, 0.3f);
        pose.Update(tank, 0.3f, animation);
        Assert.Equal(rest, pose[track]);
        Matrix aimed = pose[mount] * Matrix.CreateRotationY(ModelPose.BodyYaw(tank));
        Assert.True(Vector3.Distance(aimed.Backward, Vector3.UnitX) < 0.001f);
        tank.ApplyMovement(FixedVector2.FromPixels(1, 0), FixedVector2.FromPixels(1, 0), 64);
        animation.Advance(tank, 10, 0.4f);
        pose.Update(tank, 0.4f, animation);
        Matrix driven = pose[track];
        Assert.NotEqual(rest, driven);
        tank.ApplyRotation(0);
        animation.Advance(tank, 10, 0.5f);
        pose.Update(tank, 0.5f, animation);
        Assert.Equal(driven, pose[track]);
    }

    /// <summary>Distance and camera foreshortening control stride independently of frame rate.</summary>
    [Fact]
    public void MovementUsesTravelAcrossTurnsAndStops()
    {
        MobileEntity unit = UnitFactory.Create(UnitDefinitionCatalog.Get(6), FixedVector2.Zero, 0, Guid.NewGuid(), 0);
        var animation = new ModelAnimationController();
        float scale = 10 / ModelAnimationController.CycleLength(6);
        animation.Advance(unit, scale, 0);
        Assert.Equal(0, animation.Phase);

        unit.ApplyMovement(FixedVector2.FromPixels(2, 0), FixedVector2.FromPixels(1, 0), 64);
        animation.Advance(unit, scale, 0.1f);
        Assert.Equal(0.2f, animation.Phase, 5);
        animation.Advance(unit, scale, 0.2f);
        Assert.Equal(0.2f, animation.Phase, 5);

        unit.ApplyMovement(FixedVector2.FromPixels(2, 2), FixedVector2.FromPixels(0, 2), 128);
        float phase = 0.2f + 0.2f / ModelAlignment.SinElevation;
        animation.Advance(unit, scale, 0.25f);
        Assert.Equal(phase, animation.Phase, 5);
        unit.ApplyMovement(FixedVector2.Zero, FixedVector2.Zero, 0);
        animation.Advance(unit, scale, 5);
        Assert.Equal(phase, animation.Phase, 5);
    }

    /// <summary>Checks an interrupted walk and the held attack pose without firing.</summary>
    [Fact]
    public void BlendsWalkAndAimFromCurrentWeights()
    {
        var unit = (Infantry)UnitFactory.Create(UnitDefinitionCatalog.Get(9), FixedVector2.Zero, 0, Guid.NewGuid(), 0);
        var animation = new ModelAnimationController();
        animation.Advance(unit, 10, 0);
        unit.ApplyMovement(FixedVector2.FromPixels(1, 0), FixedVector2.FromPixels(1, 0), 64);
        animation.Advance(unit, 10, 0.075f);
        Assert.Equal(0.5f, animation.Motion, 4);

        unit.ApplyRotation(64);
        unit.BeginIdleAttackPose();
        animation.Advance(unit, 10, 0.125f);
        Assert.InRange(animation.Motion, 0.16f, 0.17f);
        Assert.Equal(0.5f, animation.Attack, 4);
        animation.Advance(unit, 10, 0.2f);
        Assert.Equal(0, animation.Motion);
        Assert.Equal(1, animation.Attack);
        Assert.False(unit.IsFiring);

        unit.EndIdlePose();
        animation.Advance(unit, 10, 0.275f);
        Assert.Equal(0.5f, animation.Attack, 4);
        animation.Advance(unit, 10, 0.4f);
        Assert.Equal(0, animation.Attack);
    }

    /// <summary>Every conventional infantry weapon has a distinct attack pose at every zoom level.</summary>
    [Fact]
    public void ArmedInfantryCanAimAtEveryDetailLevel()
    {
        for (int id = 6; id <= 20; id++)
        {
            var unit = (Infantry)UnitFactory.Create(UnitDefinitionCatalog.Get(id), FixedVector2.Zero, 0, Guid.NewGuid(), 0);
            for (int detail = 0; detail <= 2; detail++)
            {
                string name = $"{ModelCatalog.Name(id)}_LOD{detail}.glb";
                var model = ModelRoot.Load(Directory.GetFiles(Root, name, SearchOption.AllDirectories).Single());
                var pose = new ModelPose(model);
                var controller = new ModelAnimationController();
                controller.Advance(unit, 10, 0);
                pose.Update(unit, 0, controller);
                Matrix[] rest = model.LogicalNodes.Select(n => pose[n.LogicalIndex]).ToArray();

                unit.FiringTicks = 1;
                controller.Advance(unit, 10, 0.12f);
                pose.Update(unit, 0.12f, controller);
                Assert.True(model.LogicalNodes.Any(n =>
                    Vector3.Distance(rest[n.LogicalIndex].Backward, pose[n.LogicalIndex].Backward) > 0.03f), name);
                unit.FiringTicks = 0;
            }
        }
    }

    /// <summary>All split barrels recoil along turret aim without moving the base or replaying old shots.</summary>
    [Theory]
    [InlineData(52)]
    [InlineData(53)]
    [InlineData(54)]
    [InlineData(56)]
    [InlineData(57)]
    [InlineData(60)]
    [InlineData(61)]
    [InlineData(62)]
    [InlineData(68)]
    [InlineData(70)]
    [InlineData(71)]
    [InlineData(150)]
    [InlineData(154)]
    public void BarrelRecoilFollowsAimAndShotEvents(int id)
    {
        var unit = UnitFactory.Create(UnitDefinitionCatalog.Get(id), FixedVector2.Zero, 0, Guid.NewGuid(), 0);
        if (unit.SecondarySprite is { } weapon)
        {
            weapon.Angle = 64;
        }

        for (int detail = 0; detail <= 2; detail++)
        {
            string name = $"{ModelCatalog.Name(id)}_LOD{detail}.glb";
            var model = ModelRoot.Load(Directory.GetFiles(Root, name, SearchOption.AllDirectories).Single());
            var pose = new ModelPose(model);
            var controller = new ModelAnimationController();
            Node barrel = model.LogicalNodes.Single(n => n.Name is "Barrel" or "Gatling");
            int mount = barrel.VisualParent!.LogicalIndex;
            unit.FiringTicks = 4;
            controller.Advance(unit, 10, 0);
            pose.Update(unit, 0, controller);
            Matrix start = pose[barrel.LogicalIndex];
            Matrix pivot = pose[mount];
            Assert.Equal(0, controller.Recoil);
            Assert.Equal(0, controller.Flash);

            unit.ShotSequence++;
            controller.Advance(unit, 10, 0.05f);
            pose.Update(unit, 0.05f, controller);
            Assert.Equal(1, controller.Flash);
            Vector3 delta = pose[barrel.LogicalIndex].Translation - start.Translation;
            Assert.True(Vector3.Dot(delta, pivot.Backward) < -0.04f, name);
            Assert.Equal(pivot, pose[mount]);

            controller.Advance(unit, 10, 0.14f);
            Assert.Equal(0, controller.Flash);
            Assert.InRange(controller.Recoil, 0.24f, 0.26f);
            controller.Advance(unit, 10, 0.3f);
            pose.Update(unit, 0.3f, controller);
            Assert.Equal(start, pose[barrel.LogicalIndex]);
        }
    }

    /// <summary>A volley restarts the upper-body kick while the feet remain planted.</summary>
    [Fact]
    public void InfantryReactsToEachShotWithoutMovingItsFeet()
    {
        var unit = UnitFactory.Create(UnitDefinitionCatalog.Get(6), FixedVector2.Zero, 0, Guid.NewGuid(), 0);
        var model = ModelRoot.Load(Directory.GetFiles(Root, "MachineGunner_LOD0.glb", SearchOption.AllDirectories).Single());
        var pose = new ModelPose(model);
        var controller = new ModelAnimationController();
        unit.FiringTicks = 3;
        unit.ShotSequence = 55;
        controller.Advance(unit, 10, 0);
        pose.Update(unit, 0, controller);
        Matrix foot = pose.Attachment("Leg1Foot")!.Value;
        Matrix weapon = pose.Attachment("Weapon")!.Value;
        Assert.Equal(0, controller.Flash);

        unit.ShotSequence++;
        controller.Advance(unit, 10, 0.05f);
        pose.Update(unit, 0.05f, controller);
        Assert.Equal(foot, pose.Attachment("Leg1Foot"));
        Assert.NotEqual(weapon, pose.Attachment("Weapon"));
        Assert.Equal(1, controller.Flash);

        controller.Advance(unit, 10, 0.15f);
        Assert.Equal(0, controller.Flash);
        unit.ShotSequence++;
        controller.Advance(unit, 10, 0.16f);
        Assert.Equal(1, controller.Flash);
        Assert.Equal(1, controller.Recoil);

        unit.ShotSequence++;
        controller.Advance(unit, 10, 2);
        Assert.Equal(0, controller.Flash);
        Assert.Equal(0, controller.Recoil);
        Assert.Equal(58u, unit.ShotSequence);
    }
}
