/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using Microsoft.Xna.Framework;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies footprint-based building discovery for area damage.</summary>
public sealed class BuildingSplashTests
{
    /// <summary>Reserved cells and holes cannot grant a hit even when the distance test passes.</summary>
    [Theory]
    [InlineData(87, 336, 368)]
    [InlineData(88, 304, 272)]
    public void ReservedCellsDoNotReceiveSplash(int definitionId, int x, int y)
    {
        var map = new GameMap(30, 30);
        StructureEntity building = AddBuilding(map, definitionId);
        FixedVector2 impact = FixedVector2.FromPixels(x, y);
        int before = building.HitPoints;
        WeaponDefinition weapon = WeaponCatalog.Get(4);
        Assert.True(SplashDamage.IsWithinRadius(impact, building.Position, 4,
            CombatDefinitionCatalog.Get(definitionId).SizeClass));
        Assert.Equal(0, new SplashDamage(map, new DamageResolver(map)).Apply(CreateShot(weapon, impact), weapon));
        Assert.Equal(before, building.HitPoints);
    }

    /// <summary>A tower remains vulnerable through footprint cells although it does not block shots.</summary>
    [Fact]
    public void ShootThroughTowerHasSplashOccupancy()
    {
        var map = new GameMap(30, 30);
        StructureEntity tower = AddBuilding(map, 103);
        FixedVector2 impact = FixedVector2.FromPixels(312, 320);
        Assert.True(CombatDefinitionCatalog.Get(103).IsShootThrough);
        Assert.False(new CombatTickIndex(map).TryGetBlockingStructure(new Point(9, 10), out _));
        WeaponDefinition weapon = WeaponCatalog.Get(4);
        Assert.Equal(1, new SplashDamage(map, new DamageResolver(map)).Apply(CreateShot(weapon, impact), weapon));
    }

    /// <summary>Every mask cell is indexed exactly, including irregular masks and towers.</summary>
    [Theory]
    [InlineData(75)]
    [InlineData(87)]
    [InlineData(88)]
    [InlineData(91)]
    [InlineData(103)]
    [InlineData(118)]
    public void SplashIndexUsesMaskRatherThanBoundingRectangle(int definitionId)
    {
        var map = new GameMap(30, 30);
        StructureEntity building = AddBuilding(map, definitionId);
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(definitionId).Footprint;
        Rectangle bounds = footprint.GetTileBounds(10, 10);
        var index = new CombatTickIndex(map);
        for (int row = 0; row < footprint.HeightInTiles; row++)
        {
            for (int column = 0; column < footprint.WidthInTiles; column++)
            {
                DamageableEntity[] found = index.EnumerateGroundSplash(
                    new Rectangle(bounds.X + column, bounds.Y + row, 1, 1)).ToArray();
                if (footprint.IsOccupiedCell(column, row))
                {
                    Assert.Same(building, Assert.Single(found));
                }
                else
                {
                    Assert.Empty(found);
                }
            }
        }
        // The general acquisition index still uses only the anchor.
        Assert.Single(index.GetDamageable(new Point(10, 10)));
        Assert.Empty(index.GetDamageable(new Point(9, 10)));
    }

    /// <summary>A blast on an occupied edge finds a building whose anchor is outside the window.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OccupiedEdgeIsHitWithoutAnchorInWindow(bool pulse)
    {
        var map = new GameMap(30, 30);
        StructureEntity building = AddBuilding(map, 75);
        FixedVector2 impact = FixedVector2.FromPixels(304, 336);
        int before = building.HitPoints;
        var splash = new SplashDamage(map, new DamageResolver(map));
        WeaponDefinition weapon = WeaponCatalog.Get(4);
        Assert.Equal(4, weapon.SplashRadiusInPixels);
        Assert.NotEqual(CombatGeometry.ToTile(impact), CombatGeometry.ToTile(building.Position));
        int hits = pulse ? splash.ApplyPulse(impact, 4, 100) : splash.Apply(CreateShot(weapon, impact), weapon);
        Assert.Equal(1, hits);
        Assert.Equal(pulse ? 100 : weapon.GetDefaultBaseDamage(DamageClass.Building), before - building.HitPoints);
    }

    /// <summary>Several occupied cells in the blast still produce only one building hit.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultiCellBuildingIsDamagedOnlyOnce(bool pulse)
    {
        var map = new GameMap(30, 30);
        StructureEntity building = AddBuilding(map, 75);
        int before = building.HitPoints;
        WeaponDefinition weapon = WeaponCatalog.Get(1);
        var splash = new SplashDamage(map, new DamageResolver(map));
        int hits = pulse ? splash.ApplyPulse(building.Position, 64, 100)
            : splash.Apply(CreateShot(weapon, building.Position), weapon);
        Assert.Equal(1, hits);
        Assert.Equal(pulse ? 100 : weapon.GetDefaultBaseDamage(DamageClass.Building), before - building.HitPoints);
    }

    /// <summary>Finding an occupied cell does not replace the size-adjusted distance test.</summary>
    [Fact]
    public void FootprintOverlapStillRequiresRadiusCheck()
    {
        var map = new GameMap(30, 30);
        StructureEntity building = AddBuilding(map, 75);
        FixedVector2 impact = FixedVector2.FromPixels(288, 336);
        Assert.Contains(building, new CombatTickIndex(map).EnumerateGroundSplash(new Rectangle(9, 10, 1, 1)));
        Assert.False(SplashDamage.IsWithinRadius(impact, building.Position, 4, 2));
        WeaponDefinition weapon = WeaponCatalog.Get(4);
        Assert.Equal(0, new SplashDamage(map, new DamageResolver(map)).Apply(CreateShot(weapon, impact), weapon));
    }

    /// <summary>Creates an operational structure at its footprint-aligned anchor.</summary>
    private static StructureEntity AddBuilding(GameMap map, int definitionId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        StructureEntity building = StructureFactory.Create(definition, definition.Footprint.GetAnchorPosition(10, 10), 2);
        building.EnterState(StructureState.Operational, Fixed64.FromInt32(1));
        map.AddEntity(building);
        return building;
    }

    /// <summary>Creates a ground impact carrying the weapon's unchanged damage columns.</summary>
    private static Projectile CreateShot(WeaponDefinition weapon, FixedVector2 position) => new(
        position, 1, 0, weapon.WeaponId, Guid.NewGuid(), Guid.Empty, position,
        Enum.GetValues<DamageClass>().Select(weapon.GetDefaultBaseDamage).ToArray());
}
