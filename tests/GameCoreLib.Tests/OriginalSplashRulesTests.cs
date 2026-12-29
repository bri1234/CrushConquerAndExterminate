/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks ground-splash tile bounds and same-owner protection.</summary>
public sealed class OriginalSplashRulesTests
{
    /// <summary>A sub-tile blast must not be rounded up to a whole tile in every direction.</summary>
    [Theory]
    [InlineData(287, false)]
    [InlineData(288, true)]
    [InlineData(319, true)]
    [InlineData(320, false)]
    public void SmallRadiusKeepsExactTileBounds(int x, bool hit)
    {
        var map = new GameMap(20, 20);
        var target = new Vehicle(FixedVector2.FromPixels(x, 300), 5000, 2, 69, 164);
        map.AddEntity(target);
        WeaponDefinition weapon = WeaponCatalog.Get(CombatDefinitionCatalog.Get(6).WeaponIds[0]);
        Assert.Equal(4, weapon.SplashRadiusInPixels);
        Assert.True(SplashDamage.IsWithinRadius(CreateShot(weapon).Position, target.Position, 4, 2));
        Assert.Equal(hit ? 1 : 0,
            new SplashDamage(map, new DamageResolver(map)).Apply(CreateShot(weapon), weapon));
    }

    /// <summary>Size adjustment does not widen the inclusive ground tile window.</summary>
    [Theory]
    [InlineData(255, false, false)]
    [InlineData(256, false, true)]
    [InlineData(351, false, true)]
    [InlineData(352, false, false)]
    [InlineData(255, true, false)]
    [InlineData(256, true, true)]
    [InlineData(351, true, true)]
    [InlineData(352, true, false)]
    public void GroundWindowUsesImpactPixelBounds(int coordinate, bool vertical, bool hit)
    {
        var map = new GameMap(20, 20);
        FixedVector2 position = FixedVector2.FromPixels(vertical ? 300 : coordinate, vertical ? coordinate : 300);
        var target = new Vehicle(position, 5000, 2, 69, 164);
        map.AddEntity(target);
        WeaponDefinition weapon = WeaponCatalog.Get(CombatDefinitionCatalog.Get(9).WeaponIds[0]);
        Projectile shot = CreateShot(weapon);
        Assert.Equal(20, weapon.SplashRadiusInPixels);
        Assert.True(SplashDamage.IsWithinRadius(shot.Position, target.Position, 20, 2));

        int hits = new SplashDamage(map, new DamageResolver(map)).Apply(shot, weapon);

        Assert.Equal(hit ? 1 : 0, hits);
        Assert.Equal(hit, target.HitPoints < target.MaximumHitPoints);
    }

    /// <summary>Ownerless ground pulses use the same tile-window restriction.</summary>
    [Fact]
    public void GroundPulseDoesNotReachTheExtraTile()
    {
        var map = new GameMap(20, 20);
        var target = new Vehicle(FixedVector2.FromPixels(352, 300), 5000, 2, 69, 164);
        map.AddEntity(target);
        Assert.Equal(0, new SplashDamage(map, new DamageResolver(map))
            .ApplyPulse(FixedVector2.FromPixels(300, 300), 20, 100));
        Assert.Equal(target.MaximumHitPoints, target.HitPoints);
    }

    /// <summary>The ground tile bounds must not truncate the separate air-target pass.</summary>
    [Fact]
    public void AirTargetOutsideGroundWindowStillReceivesSplash()
    {
        var map = new GameMap(20, 20);
        var target = new Aircraft(FixedVector2.FromPixels(352, 300), 5000, 2, 124, 180)
        {
            Height = Fixed64.FromInt32(1),
        };
        map.AddEntity(target);
        WeaponDefinition weapon = WeaponCatalog.Get(CombatDefinitionCatalog.Get(9).WeaponIds[0]);
        Assert.Equal(1, new SplashDamage(map, new DamageResolver(map)).Apply(CreateShot(weapon), weapon));
    }

    /// <summary>Own troops are protected by the flag, but a different allied owner is not.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProtectionChecksOwnerRatherThanAlliance(bool flame)
    {
        var map = new GameMap(20, 20);
        var match = new MultiplayerMatchState(new Dictionary<int, int> { [1] = 1, [2] = 1, [3] = 2 },
            MultiplayerVictoryMode.DeathMatch);
        Assert.True(match.AreAllied(1, 2));
        int definitionId = flame ? 12 : 6;
        var own = new Infantry(FixedVector2.FromPixels(300, 300), 5000, 1, definitionId, 212);
        var ally = new Infantry(FixedVector2.FromPixels(300, 300), 5000, 2, definitionId, 212);
        var enemy = new Infantry(FixedVector2.FromPixels(300, 300), 5000, 3, definitionId, 212);
        map.AddEntity(own);
        map.AddEntity(ally);
        map.AddEntity(enemy);
        WeaponFlags flag = flame ? WeaponFlags.FlameWeapon : WeaponFlags.NoFriendlySplash;
        WeaponDefinition weapon = WeaponCatalog.All.First(value => value.HasSplash && value.Flags.HasFlag(flag));

        Assert.Equal(2, new SplashDamage(map, new DamageResolver(map, match: match)).Apply(CreateShot(weapon), weapon));
        Assert.Equal(own.MaximumHitPoints, own.HitPoints);
        Assert.True(ally.HitPoints < ally.MaximumHitPoints);
        Assert.Equal(ally.HitPoints, enemy.HitPoints);
    }

    /// <summary>The ground-only protection flag does not protect the owner's airborne units.</summary>
    [Fact]
    public void NoFriendlySplashFlagIsGroundOnly()
    {
        var map = new GameMap(20, 20);
        var own = new Aircraft(FixedVector2.FromPixels(300, 300), 5000, 1, 124, 180)
        {
            Height = Fixed64.FromInt32(1),
        };
        map.AddEntity(own);
        WeaponDefinition weapon = WeaponCatalog.All.First(value => value.HasSplash &&
            value.Flags.HasFlag(WeaponFlags.NoFriendlySplash) && value.GetDefaultBaseDamage(DamageClass.Aircraft) > 0);
        Assert.Equal(1, new SplashDamage(map, new DamageResolver(map)).Apply(CreateShot(weapon), weapon));
        Assert.True(own.HitPoints < own.MaximumHitPoints);
    }

    /// <summary>Creates an impact at a sub-tile position without needing a live shooter.</summary>
    private static Projectile CreateShot(WeaponDefinition weapon) => new(
        FixedVector2.FromPixels(300, 300), 1, 0, weapon.WeaponId, Guid.NewGuid(), Guid.Empty,
        FixedVector2.FromPixels(300, 300),
        Enum.GetValues<DamageClass>().Select(weapon.GetDefaultBaseDamage).ToArray());
}
