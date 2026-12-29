/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies that oil sources catch fire, burn down, and can be capped again.</summary>
public sealed class OilFireTests
{
    /// <summary>The Remnants machine gunner, whose blast is the smallest in the game.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants grenadier, a generic weapon with a twenty pixel blast.</summary>
    private const int GrenadierDefinitionId = 9;

    /// <summary>The Remnants drillrig.</summary>
    private const int DrillrigDefinitionId = 87;

    /// <summary>The tile the oil source in these tests sits on.</summary>
    private const int SourceTile = 8;

    /// <summary>A blast that reaches an oil source sets it alight.</summary>
    [Fact]
    public void BlastSetsAnOilSourceAlight()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map);

        Assert.False(oilPatch.IsBurning);

        Detonate(map, GrenadierDefinitionId, oilPatch.Position);

        Assert.True(oilPatch.IsBurning);
        Assert.Equal(OilPatch.BurnIntervalTicks, oilPatch.BurnCooldownTicks);
    }

    /// <summary>
    /// Even the smallest blast in the game sets an oil source alight.
    /// </summary>
    [Fact]
    public void TheSmallestBlastInTheGameSetsAnOilSourceAlight()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map);

        Detonate(map, GunnerDefinitionId, oilPatch.Position);

        Assert.True(oilPatch.IsBurning);
    }

    /// <summary>A blast that falls short of the source leaves it alone.</summary>
    [Fact]
    public void DistantBlastLeavesTheSourceAlone()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map);

        Detonate(
            map,
            GrenadierDefinitionId,
            Offset(oilPatch.Position, 6 * MapTile.WidthInPixels, 0));

        Assert.False(oilPatch.IsBurning);
    }

    /// <summary>A source under a drillrig does not catch fire.</summary>
    [Fact]
    public void CappedSourceDoesNotCatchFire()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map);
        oilPatch.Occupy(Guid.NewGuid());

        Detonate(map, GrenadierDefinitionId, oilPatch.Position);

        Assert.False(oilPatch.IsBurning);
    }

    /// <summary>A source with nothing left in it has nothing to burn.</summary>
    [Fact]
    public void EmptySourceDoesNotCatchFire()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map);
        oilPatch.RestoreOilState(0, isOilUnlimited: false);

        Detonate(map, GrenadierDefinitionId, oilPatch.Position);

        Assert.False(oilPatch.IsBurning);
    }

    /// <summary>A fire eats ten oil every fifth tick.</summary>
    [Fact]
    public void FireConsumesOilOnEveryPulse()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map, oilContent: 1_000);
        oilPatch.Ignite();
        var fires = new OilFireSystem(map);

        for (int tick = 1; tick < OilPatch.BurnIntervalTicks; tick++)
        {
            fires.AdvanceTick();
            Assert.Equal(1_000, oilPatch.OilContent);
        }

        fires.AdvanceTick();

        Assert.Equal(1_000 - OilPatch.BurnOilPerPulse, oilPatch.OilContent);

        for (int tick = 0; tick < OilPatch.BurnIntervalTicks; tick++)
        {
            fires.AdvanceTick();
        }

        Assert.Equal(1_000 - (2 * OilPatch.BurnOilPerPulse), oilPatch.OilContent);
    }

    /// <summary>A source that is not alight consumes nothing.</summary>
    [Fact]
    public void UnlitSourceIsLeftAlone()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map, oilContent: 1_000);
        var fires = new OilFireSystem(map);

        for (int tick = 0; tick < 4 * OilPatch.BurnIntervalTicks; tick++)
        {
            fires.AdvanceTick();
        }

        Assert.Equal(1_000, oilPatch.OilContent);
        Assert.Equal(0, oilPatch.BurnCooldownTicks);
    }

    /// <summary>A fire scorches whoever stands in it and spares whoever keeps clear.</summary>
    [Fact]
    public void FireScorchesWhatStandsInIt()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map, oilContent: 1_000);
        Infantry inside = AddGunner(map, Offset(oilPatch.Position, 8, 0));
        Infantry outside = AddGunner(
            map,
            Offset(oilPatch.Position, OilPatch.BurnRadiusInPixels + 8, 0));
        int startingHitPoints = inside.HitPoints;
        oilPatch.Ignite();

        Pulse(map);

        Assert.Equal(startingHitPoints - OilPatch.BurnDamagePerPulse, inside.HitPoints);
        Assert.Equal(startingHitPoints, outside.HitPoints);
    }

    /// <summary>A source that has burnt out goes out and leaves the map.</summary>
    [Fact]
    public void BurntOutSourceLeavesTheMap()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map, oilContent: 2 * OilPatch.BurnOilPerPulse);
        oilPatch.Ignite();

        Pulse(map);

        Assert.True(oilPatch.IsBurning);
        Assert.Contains(oilPatch, map.Entities);

        Pulse(map);

        Assert.False(oilPatch.IsBurning);
        Assert.Equal(0, oilPatch.OilContent);
        Assert.DoesNotContain(oilPatch, map.Entities);
    }

    /// <summary>An inexhaustible source burns without ever running out.</summary>
    [Fact]
    public void UnlimitedSourceBurnsOn()
    {
        GameMap map = CreateMap();
        OilPatch oilPatch = AddOilPatch(map);
        oilPatch.RestoreOilState(OilPatch.MaximumOilContent, isOilUnlimited: true);
        oilPatch.Ignite();

        for (int pulse = 0; pulse < 5; pulse++)
        {
            Pulse(map);
        }

        Assert.True(oilPatch.IsBurning);
        Assert.Equal(OilPatch.MaximumOilContent, oilPatch.OilContent);
        Assert.Contains(oilPatch, map.Entities);
    }

    /// <summary>A drillrig shot off its source sets the source alight.</summary>
    [Fact]
    public void DestroyedDrillrigSetsItsSourceAlight()
    {
        GameMap map = CreateMap();
        var buildings = new BuildingSystem(map);
        (OilPatch oilPatch, Building drillrig) = AddCappedSource(map);

        buildings.ApplyDamage(drillrig.Id, drillrig.MaximumHitPoints);
        while (map.Entities.Contains(drillrig))
        {
            TestDestruction.AdvanceTick(map, buildings);
        }

        Assert.False(oilPatch.IsOccupied);
        Assert.True(oilPatch.IsBurning);
    }

    /// <summary>A drillrig taken apart on purpose hands its source back intact.</summary>
    [Fact]
    public void RecycledDrillrigLeavesItsSourceAlone()
    {
        GameMap map = CreateMap();
        var buildings = new BuildingSystem(map);
        (OilPatch oilPatch, Building drillrig) = AddCappedSource(map);

        buildings.StartRecycling(drillrig.Id);
        while (map.Entities.Contains(drillrig))
        {
            TestDestruction.AdvanceTick(map, buildings);
        }

        Assert.False(oilPatch.IsOccupied);
        Assert.False(oilPatch.IsBurning);
    }

    /// <summary>Capping a burning source with a new drillrig puts the fire out.</summary>
    [Fact]
    public void NewDrillrigPutsTheFireOut()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 42);
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(2 * MapTile.WidthInPixels, SourceTile * MapTile.HeightInPixels),
            UnitDefinitionCatalog.Get(45).MaximumHitPoints,
            ownerId: 1,
            definitionId: 45,
            UnitDefinitionCatalog.Get(45).SpriteId);
        vehicle.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000045"));
        OilPatch oilPatch = AddOilPatch(state.Map);
        oilPatch.Ignite();
        state.Map.AddEntity(vehicle);

        state.ApplyTick(1, [GameCommand.DeployOilExtractor(1, 1, vehicle.Id, oilPatch.Id)]);
        while (!oilPatch.IsOccupied && state.CurrentTick < 20 * GameRules.TicksPerSecond)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.True(oilPatch.IsOccupied);
        Assert.False(oilPatch.IsBurning);
        Assert.Equal(0, oilPatch.BurnCooldownTicks);
    }

    /// <summary>The fire state round-trips through the entity document.</summary>
    [Fact]
    public void FireStateRoundTripsThroughEntityDocument()
    {
        var source = new OilPatch(FixedVector2.FromPixels(320, 640), ownerId: 0, spriteId: 16);
        source.RestoreOilState(73_250, isOilUnlimited: false);
        source.Ignite();

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(source);
        OilPatch restored = Assert.IsType<OilPatch>(GameLevelArchiveData.CreateEntity(document));

        Assert.True(document.IsBurning);
        Assert.Equal(OilPatch.BurnIntervalTicks, document.BurnCooldownTicks);
        Assert.True(restored.IsBurning);
        Assert.Equal(OilPatch.BurnIntervalTicks, restored.BurnCooldownTicks);
    }

    /// <summary>The fire takes part in the deterministic snapshot and its hash.</summary>
    [Fact]
    public void FireParticipatesInSnapshotAndHash()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 42);
        var source = new OilPatch(FixedVector2.FromPixels(320, 640), ownerId: 0, spriteId: 16);
        source.RestoreOilState(50_000, isOilUnlimited: false);
        source.Ignite();
        state.Map.AddEntity(source);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        OilPatch restoredSource = Assert.Single(restored.Map.Entities.OfType<OilPatch>());

        Assert.True(restoredSource.IsBurning);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        restoredSource.Extinguish();
        Assert.NotEqual(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Moves a world position by a pixel offset.</summary>
    /// <param name="position">The position to move.</param>
    /// <param name="pixelX">The horizontal offset.</param>
    /// <param name="pixelY">The vertical offset.</param>
    /// <returns>The moved position.</returns>
    private static FixedVector2 Offset(FixedVector2 position, int pixelX, int pixelY) =>
        new(position.X + Fixed64.FromInt32(pixelX), position.Y + Fixed64.FromInt32(pixelY));

    /// <summary>Runs enough ticks for one pulse of every burning source.</summary>
    /// <param name="map">The map holding the sources.</param>
    private static void Pulse(GameMap map)
    {
        var fires = new OilFireSystem(map);
        for (int tick = 0; tick < OilPatch.BurnIntervalTicks; tick++)
        {
            fires.AdvanceTick();
        }
    }

    /// <summary>Detonates one weapon of a definition at a world position.</summary>
    /// <param name="map">The map receiving the blast.</param>
    /// <param name="definitionId">The definition whose first weapon detonates.</param>
    /// <param name="position">The impact position.</param>
    private static void Detonate(GameMap map, int definitionId, FixedVector2 position)
    {
        int weaponId = CombatDefinitionCatalog.Get(definitionId).WeaponIds[0];
        WeaponDefinition weapon = WeaponCatalog.Get(weaponId);
        int[] damage = Enum.GetValues<DamageClass>().Select(weapon.GetDefaultBaseDamage).ToArray();
        var shell = new Projectile(
            position,
            ownerId: 1,
            spriteId: 0,
            weaponId,
            shooterId: Guid.NewGuid(),
            targetEntityId: Guid.Empty,
            position,
            damage);
        map.AddEntity(shell);
        new SplashDamage(map, new DamageResolver(map)).Apply(shell, weapon);
        map.RemoveEntity(shell);
    }

    /// <summary>Creates a map wide enough for a source and a blast beside it.</summary>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260829);
        return map;
    }

    /// <summary>Adds one oil source at the fixed test tile.</summary>
    /// <param name="map">The map receiving the source.</param>
    /// <param name="oilContent">The oil the source starts with.</param>
    /// <returns>The new source.</returns>
    private static OilPatch AddOilPatch(GameMap map, int oilContent = OilPatch.MaximumOilContent)
    {
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(
                SourceTile * MapTile.WidthInPixels,
                SourceTile * MapTile.HeightInPixels),
            ownerId: 0,
            spriteId: 16);
        oilPatch.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000016"));
        oilPatch.RestoreOilState(oilContent, isOilUnlimited: false);
        map.AddEntity(oilPatch);
        return oilPatch;
    }

    /// <summary>Adds one operational drillrig standing on its own source.</summary>
    /// <param name="map">The map receiving both.</param>
    /// <returns>The source and the drillrig capping it.</returns>
    private static (OilPatch OilPatch, Building Drillrig) AddCappedSource(GameMap map)
    {
        OilPatch oilPatch = AddOilPatch(map, oilContent: 40_000);
        Point anchor = oilPatch.AnchorCell;
        Building drillrig = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(DrillrigDefinitionId),
            BuildingDefinitionCatalog.Get(DrillrigDefinitionId).Footprint.GetAnchorPosition(
                anchor.X,
                anchor.Y),
            ownerId: 1));
        map.AddEntity(drillrig);
        drillrig.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        drillrig.RestoreOilState(oilPatch.OilContent, oilPatch.IsOilUnlimited);
        oilPatch.Occupy(drillrig.Id);
        return (oilPatch, drillrig);
    }

    /// <summary>Adds one machine gunner at a world position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="position">The unit position.</param>
    /// <returns>The new unit.</returns>
    private static Infantry AddGunner(GameMap map, FixedVector2 position)
    {
        var unit = new Infantry(
            position,
            maximumHitPoints: 450,
            ownerId: 2,
            GunnerDefinitionId,
            spriteId: 212);
        map.AddEntity(unit);
        return unit;
    }
}
