/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks combat arithmetic and impact rules against concrete reference cases.</summary>
public sealed class OriginalCombatRulesTests
{
    /// <summary>Uses the default armour fraction instead of its rounded percentage view.</summary>
    [Fact]
    public void ColossusTakes403DamageFromA500PointHit()
    {
        var map = new GameMap(32, 32);
        var colossus = new Vehicle(FixedVector2.FromPixels(300, 300), 2000, 2, 148, 0);
        map.AddEntity(colossus);

        Assert.Equal(50, CombatDefinitionCatalog.Get(148).DefaultBaseArmor);
        Assert.Equal(403, new DamageResolver(map).Apply(colossus, 500));
        Assert.Equal(1597, colossus.HitPoints);
    }

    /// <summary>Adds raw upgrade and temporary armour before rounding the damage reduction.</summary>
    [Fact]
    public void ArmorBonusesAddBeforeRounding()
    {
        var map = new GameMap(32, 32);
        Infantry target = AddInfantry(map, 6, 2, 300);
        target.RestoreProductionState(1, 0);
        target.TemporaryArmorBonus = 38;
        Assert.Equal(397, new DamageResolver(map).Apply(target, 500));
        target.TemporaryArmorBonus = 256;
        Assert.Equal(0, new DamageResolver(map).Apply(target, 500));
        Assert.Equal(0, DamageResolver.GetDamageAfterArmor(int.MaxValue, 512));
    }

    /// <summary>Stores the truncated veteran bonus in the projectile at launch.</summary>
    [Fact]
    public void VeteranDamageIsFixedAtLaunchUsingOriginalFractions()
    {
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, 7, 1, 300);
        attacker.RandomState = 1;
        Infantry target = AddInfantry(map, 6, 2, 400);
        attacker.RestoreCombatState(0, 0, 0, veteranRank: 1);
        attacker.AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        target.AssignAction(UnitActionKind.RepairBuilding, attacker.Id, target.Position);
        var combat = new CombatSystem(map);
        for (int tick = 0; tick < 20 && !map.Entities.OfType<Projectile>().Any(); tick++)
        {
            combat.AdvanceTick();
        }

        Projectile shot = Assert.Single(map.Entities.OfType<Projectile>());
        Assert.Equal(239, shot.GetDamage(DamageClass.Infantry));
        attacker.RestoreCombatState(0, 0, 0, veteranRank: 2);
        Assert.Equal(239, shot.GetDamage(DamageClass.Infantry));
    }

    /// <summary>Credits overkill rather than limiting experience to a victim's remaining HP.</summary>
    [Fact]
    public void LethalHitCreditsFullPostArmorDamage()
    {
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, 6, 1, 300);
        Infantry victim = AddInfantry(map, 6, 2, 400);
        victim.ApplyDamage(victim.HitPoints - 10);

        Assert.Equal(10, new DamageResolver(map).Apply(victim, 500, attacker));
        Assert.Equal(500, attacker.Experience);
    }

    /// <summary>Verifies which buildings grant experience when damaged.</summary>
    [Theory]
    [InlineData(75, 0)]
    [InlineData(103, 100)]
    public void BuildingExperienceRequiresTheOriginalFlag(int definitionId, int experience)
    {
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, 6, 1, 300);
        StructureEntity target = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId), FixedVector2.FromPixels(480, 480), 2);
        target.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        map.AddEntity(target);

        Assert.Equal(100, new DamageResolver(map).Apply(target, 100, attacker));
        Assert.Equal(experience, attacker.Experience);
    }

    /// <summary>Tests the current rank at impact, including the maximum 255/256 chance.</summary>
    [Theory]
    [InlineData(0, 153, 0)]
    [InlineData(1, 153, 50)]
    [InlineData(2, 255, 0)]
    public void AccuracyUsesTheImpactRankAndRandomByte(int rank, int roll, int expectedDamage)
    {
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, rank == 2 ? 18 : 6, 1, 300);
        Infantry target = AddInfantry(map, 6, 2, 400);
        Projectile shot = AddShot(map, attacker, target, 4, 50);
        shot.RandomState = SeedForRoll(roll);
        attacker.RestoreCombatState(0, 0, 0, veteranRank: rank);
        new ProjectileSystem(map, new DamageResolver(map)).Impact(shot, WeaponCatalog.Get(4));

        Assert.Equal(target.MaximumHitPoints - expectedDamage, target.HitPoints);
    }

    /// <summary>Suppresses both entity and ground hits when a direct shot's shooter is invalid.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DirectHitsRequireALivingShooter(bool groundShot, bool removeShooter)
    {
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, 6, 1, 300);
        Infantry target = AddInfantry(map, 6, 2, 400);
        Projectile shot = AddShot(map, attacker, target, 4, 50, groundShot);
        shot.RandomState = SeedForRoll(0);
        if (removeShooter)
        {
            map.RemoveEntity(attacker);
        }
        else
        {
            attacker.ApplyDamage(attacker.HitPoints);
        }

        new ProjectileSystem(map, new DamageResolver(map)).Impact(shot, WeaponCatalog.Get(4));
        Assert.Equal(target.MaximumHitPoints, target.HitPoints);
    }

    /// <summary>Area weapons retain damage and player attribution after their shooter disappears.</summary>
    [Fact]
    public void AreaHitRetainsKillCreditWithoutShooter()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 42);
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, 9, 1, 300);
        Infantry target = AddInfantry(map, 6, 2, 400);
        Projectile shot = AddShot(map, attacker, target, 5, 1000);
        map.RemoveEntity(attacker);

        new ProjectileSystem(map, new DamageResolver(map, state.Production.Players))
            .Impact(shot, WeaponCatalog.Get(5));

        Assert.True(target.IsDestroyed);
        Assert.Equal(1, state.Production.Players[1].Kills);
        Assert.Equal(1, state.Production.Players[2].Losses);
    }

    /// <summary>Checks current tunnel occupancy and suppresses air splash only from a living tunnel shooter.</summary>
    [Fact]
    public void TunnelProtectionUsesShooterStateAtImpact()
    {
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, 9, 1, 100);
        Infantry target = AddInfantry(map, 6, 2, 400);
        map.Tiles[3, 9].Terrain = TerrainAttribute.Underground;
        map.Tiles[12, 9].Terrain = TerrainAttribute.Underground;
        var aircraft = new Aircraft(target.Position, 1500, 2, 124, 180)
        {
            Height = Fixed64.FromInt32(10),
        };
        aircraft.EnterFlightState(AircraftFlightState.Flying);
        map.AddEntity(aircraft);
        Projectile shot = AddShot(map, attacker, target, 5, 50);
        var splash = new SplashDamage(map, new DamageResolver(map));
        splash.Apply(shot, WeaponCatalog.Get(5));
        Assert.Equal(target.MaximumHitPoints - 50, target.HitPoints);
        Assert.Equal(1500, aircraft.HitPoints);

        map.Tiles[3, 9].Terrain = TerrainAttribute.Open;
        splash.Apply(shot, WeaponCatalog.Get(5));
        Assert.Equal(target.MaximumHitPoints - 50, target.HitPoints);
        Assert.Equal(1450, aircraft.HitPoints);
    }

    /// <summary>Ground splash does not use the air pass's altitude cutoff.</summary>
    [Fact]
    public void GroundSplashIgnoresImpactHeight()
    {
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, 9, 1, 100);
        Infantry target = AddInfantry(map, 6, 2, 400);
        Projectile shot = AddShot(map, attacker, target, 5, 50);
        shot.SetFlightProfile(0, 0, impactHeightInPixels: 100);
        new SplashDamage(map, new DamageResolver(map)).Apply(shot, WeaponCatalog.Get(5));
        Assert.Equal(target.MaximumHitPoints - 50, target.HitPoints);
    }

    /// <summary>A guided rocket exploding high above ground only damages the air domain.</summary>
    [Theory]
    [InlineData(24, 50)]
    [InlineData(25, 0)]
    public void GuidedAirOnlySplashDoesNotReachGround(int height, int expectedDamage)
    {
        var map = new GameMap(32, 32);
        Infantry attacker = AddInfantry(map, 15, 1, 100);
        Infantry target = AddInfantry(map, 6, 2, 400);
        Projectile shot = AddShot(map, attacker, target, 7, 50);
        shot.SetFlightProfile(0, 0, impactHeightInPixels: height);
        new ProjectileSystem(map, new DamageResolver(map)).Impact(shot, WeaponCatalog.Get(7));
        Assert.Equal(target.MaximumHitPoints - expectedDamage, target.HitPoints);
    }

    /// <summary>Creates a test infantry entity with a deterministic position and generous HP.</summary>
    private static Infantry AddInfantry(GameMap map, int definitionId, int ownerId, int x)
    {
        var unit = new Infantry(FixedVector2.FromPixels(x, 300), 1000, ownerId, definitionId, 212);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Creates an impact-ready projectile whose damage is independent of its shooter's later rank.</summary>
    private static Projectile AddShot(
        GameMap map, DamageableEntity attacker, DamageableEntity target,
        int weaponId, int damage, bool groundShot = false)
    {
        var shot = new Projectile(target.Position, attacker.OwnerId, 0, weaponId, attacker.Id,
            groundShot ? Guid.Empty : target.Id, target.Position, [damage, damage, damage, damage, damage]);
        map.AddEntity(shot);
        return shot;
    }

    /// <summary>Finds a deterministic seed exercising a specified accuracy boundary.</summary>
    private static uint SeedForRoll(int roll)
    {
        for (uint seed = 1; seed < 100000; seed++)
        {
            var random = new DeterministicRandom(seed);
            if (random.NextBelow(256) == roll)
            {
                return seed;
            }
        }

        throw new InvalidOperationException("No seed found for the requested byte.");
    }
}
