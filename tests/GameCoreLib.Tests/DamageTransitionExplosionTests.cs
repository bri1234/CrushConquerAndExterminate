/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the blasts a structure throws up when its damage band worsens.</summary>
public sealed class DamageTransitionExplosionTests
{
    /// <summary>The definition of a normal large building, which is size class three.</summary>
    private const int BuildingDefinitionId = 72;

    /// <summary>Number of blasts per damage band transition.</summary>
    private const int ExplosionCount = 3;

    /// <summary>The largest distance a blast of a size class three structure scatters.</summary>
    private const int ScatterInPixels = 32;

    /// <summary>Crossing into a worse damage band throws up three small blasts.</summary>
    [Fact]
    public void WorseDamageBandThrowsUpThreeBlasts()
    {
        var map = new GameMap(32, 32);
        Building building = AddOperationalBuilding(map);

        Assert.Equal(StructureDamageState.Healthy, building.DamageState);

        new DamageResolver(map).Apply(building, (building.MaximumHitPoints / 2) + 1);

        Assert.Equal(StructureDamageState.Damaged, building.DamageState);
        VisualEffectEntity[] effects = map.Entities.OfType<VisualEffectEntity>().ToArray();
        Assert.Equal(ExplosionCount, effects.Length);
        Assert.All(effects, effect =>
        {
            Assert.Equal(EffectFactory.ExplosionSpriteId, effect.SpriteId);
            Assert.Contains(effect.AnimationIndex, new[] { 4, 6 });
            Assert.Equal(10, effect.HeightInPixels);
            Assert.Equal(150, effect.SoundId);
        });
    }

    /// <summary>The blasts scatter around the structure anchor, not over its footprint.</summary>
    [Fact]
    public void BlastsScatterAroundTheAnchor()
    {
        var map = new GameMap(32, 32);
        Building building = AddOperationalBuilding(map);

        new DamageResolver(map).Apply(building, (building.MaximumHitPoints / 2) + 1);

        foreach (VisualEffectEntity effect in map.Entities.OfType<VisualEffectEntity>())
        {
            Assert.InRange(
                effect.Position.X.RawValue - building.Position.X.RawValue,
                -Fixed64.FromInt32(ScatterInPixels).RawValue,
                Fixed64.FromInt32(ScatterInPixels).RawValue);
            Assert.InRange(
                effect.Position.Y.RawValue - building.Position.Y.RawValue,
                -Fixed64.FromInt32(ScatterInPixels).RawValue,
                Fixed64.FromInt32(ScatterInPixels).RawValue);
        }
    }

    /// <summary>Every further hit inside the same band stays quiet.</summary>
    [Fact]
    public void FurtherHitsInsideTheSameBandStayQuiet()
    {
        var map = new GameMap(32, 32);
        Building building = AddOperationalBuilding(map);
        var damage = new DamageResolver(map);

        damage.Apply(building, (building.MaximumHitPoints / 2) + 1);
        int afterTransition = map.Entities.OfType<VisualEffectEntity>().Count();
        damage.Apply(building, 1);
        damage.Apply(building, 1);

        Assert.Equal(StructureDamageState.Damaged, building.DamageState);
        Assert.Equal(afterTransition, map.Entities.OfType<VisualEffectEntity>().Count());
    }

    /// <summary>Falling through both bands in one hit throws up one burst.</summary>
    [Fact]
    public void CrossingTwoBandsAtOnceThrowsUpOneBurst()
    {
        var map = new GameMap(32, 32);
        Building building = AddOperationalBuilding(map);

        new DamageResolver(map).Apply(building, building.MaximumHitPoints - 1);

        Assert.Equal(StructureDamageState.Critical, building.DamageState);
        Assert.Equal(ExplosionCount, map.Entities.OfType<VisualEffectEntity>().Count());
    }

    /// <summary>A construction site works its way up through the bands without blasts.</summary>
    [Fact]
    public void ConstructionSiteThrowsUpNothing()
    {
        var map = new GameMap(32, 32);
        StructureEntity site = new BuildingSystem(map).StartDirectConstruction(
            Guid.NewGuid(),
            BuildingDefinitionId,
            FixedVector2.FromPixels(160, 160),
            ownerId: 1);

        Assert.Equal(StructureState.Constructing, site.State);

        new DamageResolver(map).Apply(site, Math.Max(1, site.HitPoints - 1));

        Assert.Empty(map.Entities.OfType<VisualEffectEntity>());
    }

    /// <summary>A lethal hit leaves the effects to the destruction sequence.</summary>
    [Fact]
    public void LethalHitThrowsUpNoTransitionBlasts()
    {
        var map = new GameMap(32, 32);
        Building building = AddOperationalBuilding(map);

        new DamageResolver(map).Apply(building, building.HitPoints);

        Assert.True(building.IsDestroyed);
        Assert.Equal(StructureState.Destroying, building.State);
        Assert.Empty(map.Entities.OfType<VisualEffectEntity>());
    }

    /// <summary>Adds one finished building to a map.</summary>
    /// <param name="map">The map receiving the building.</param>
    /// <returns>The operational building.</returns>
    private static Building AddOperationalBuilding(GameMap map)
    {
        map.AssignRandomSeed(4711);
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(BuildingDefinitionId),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1));
        map.AddEntity(building);
        building.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        return building;
    }
}
