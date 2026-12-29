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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies area damage, scatter, ballistic flight, and turret rotation.
/// </summary>
public sealed class SplashDamageTests
{
    /// <summary>The Remnants machine gunner, used as a generic victim.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants grenadier: an arcing weapon with a twenty pixel blast.</summary>
    private const int GrenadierDefinitionId = 9;

    /// <summary>The Remnants rocket launcher: a guided weapon with a twenty-four pixel blast.</summary>
    private const int RocketLauncherDefinitionId = 15;

    /// <summary>
    /// Hits a large target as soon as its edge is inside the blast, not only its centre.
    /// </summary>
    /// <remarks>
    /// Without the size deduction a tank would have to be hit dead centre to take splash
    /// damage, which would make every area weapon far weaker than intended.
    /// </remarks>
    [Fact]
    public void LargeTargetsAreHitByTheirEdge()
    {
        FixedVector2 impact = FixedVector2.FromPixels(100, 100);
        FixedVector2 target = FixedVector2.FromPixels(140, 100);

        Assert.False(SplashDamage.IsWithinRadius(impact, target, radius: 20, sizeClass: 0));
        Assert.True(SplashDamage.IsWithinRadius(impact, target, radius: 20, sizeClass: 2));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => SplashDamage.IsWithinRadius(impact, target, radius: 20, sizeClass: 4));
    }

    /// <summary>
    /// Deals the same damage everywhere inside the blast, without falling off.
    /// </summary>
    [Fact]
    public void AreaDamageDoesNotFallOffWithDistance()
    {
        var map = CreateMap();
        Infantry near = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 300, pixelY: 300);
        Infantry edge = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 316, pixelY: 300);
        Projectile shell = AddShell(
            map,
            weaponId: CombatDefinitionCatalog.Get(GrenadierDefinitionId).WeaponIds[0],
            pixelX: 300,
            pixelY: 300,
            ownerId: 1);
        WeaponDefinition weapon = WeaponCatalog.Get(shell.WeaponId);

        Assert.True(weapon.HasSplash);
        int hits = new SplashDamage(map, new DamageResolver(map)).Apply(shell, weapon);

        Assert.Equal(2, hits);
        Assert.Equal(near.MaximumHitPoints - near.HitPoints, edge.MaximumHitPoints - edge.HitPoints);
        Assert.True(near.HitPoints < near.MaximumHitPoints);
    }

    /// <summary>
    /// Shields infantry inside a tunnel from a blast that goes off above ground.
    /// </summary>
    [Fact]
    public void TunnelsShieldAgainstAreaDamageFromOutside()
    {
        var map = CreateMap();
        map.Tiles[9, 9].Terrain = TerrainAttribute.Underground;
        Infantry hiding = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 300, pixelY: 300);
        Projectile shell = AddShell(
            map,
            weaponId: CombatDefinitionCatalog.Get(GrenadierDefinitionId).WeaponIds[0],
            pixelX: 300,
            pixelY: 300,
            ownerId: 1);
        WeaponDefinition weapon = WeaponCatalog.Get(shell.WeaponId);

        Assert.Equal(new Point(9, 9), CombatGeometry.ToTile(hiding.Position));
        Assert.Equal(0, new SplashDamage(map, new DamageResolver(map)).Apply(shell, weapon));
        Assert.Equal(hiding.MaximumHitPoints, hiding.HitPoints);

        // A shooter standing in the tunnel itself reaches them.
        map.Tiles[8, 8].Terrain = TerrainAttribute.Underground;
        Infantry shooter = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 270, pixelY: 270);
        map.RemoveEntity(shooter);
        shooter.RestorePersistentState(shell.ShooterId);
        map.AddEntity(shooter);
        Assert.Equal(1, new SplashDamage(map, new DamageResolver(map)).Apply(shell, weapon));
        Assert.True(hiding.HitPoints < hiding.MaximumHitPoints);
    }

    /// <summary>
    /// Spares the shooter's own side when the weapon carries that flag.
    /// </summary>
    [Fact]
    public void FriendlySplashIsSuppressedWhenTheFlagIsSet()
    {
        var map = CreateMap();
        Infantry friend = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        Infantry enemy = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 305, pixelY: 300);

        WeaponDefinition weapon = WeaponCatalog.All.First(candidate =>
            candidate.Flags.HasFlag(WeaponFlags.NoFriendlySplash) && candidate.HasSplash);
        Projectile shell = AddShell(map, weapon.WeaponId, pixelX: 300, pixelY: 300, ownerId: 1);

        new SplashDamage(map, new DamageResolver(map)).Apply(shell, weapon);

        Assert.Equal(friend.MaximumHitPoints, friend.HitPoints);
        Assert.True(enemy.HitPoints < enemy.MaximumHitPoints);
    }

    /// <summary>
    /// Displaces the impact point of a scattering weapon but not of a precise one.
    /// </summary>
    [Fact]
    public void ScatterDisplacesTheImpactPoint()
    {
        var map = CreateMap();
        Infantry shooter = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        FixedVector2 aim = FixedVector2.FromPixels(400, 400);

        WeaponDefinition scattering = WeaponCatalog.All.First(
            weapon => !weapon.Flags.HasFlag(WeaponFlags.NoScatter));
        WeaponDefinition precise = WeaponCatalog.All.First(
            weapon => weapon.Flags.HasFlag(WeaponFlags.NoScatter));

        Assert.Equal(aim, CombatScatter.Apply(shooter, aim, precise, targetSizeClass: 0));

        var offsets = new HashSet<(int X, int Y)>();
        for (int shot = 0; shot < 200; shot++)
        {
            FixedVector2 landed = CombatScatter.Apply(shooter, aim, scattering, targetSizeClass: 0);
            int offsetX = CombatGeometry.ToPixels(landed.X) - 400;
            int offsetY = CombatGeometry.ToPixels(landed.Y) - 400;
            Assert.InRange(offsetX, -8, 7);
            Assert.InRange(offsetY, -8, 7);
            offsets.Add((offsetX, offsetY));
        }

        Assert.True(offsets.Count > 20, "The scatter barely varied.");
    }

    /// <summary>
    /// Scatters twice as widely over the silhouette of a large target.
    /// </summary>
    [Fact]
    public void LargeTargetsScatterTwiceAsWide()
    {
        var map = CreateMap();
        Infantry shooter = AddUnit(map, GunnerDefinitionId, ownerId: 1, pixelX: 300, pixelY: 300);
        FixedVector2 aim = FixedVector2.FromPixels(400, 400);
        WeaponDefinition weapon = WeaponCatalog.All.First(
            candidate => !candidate.Flags.HasFlag(WeaponFlags.NoScatter));

        int widest = 0;
        for (int shot = 0; shot < 400; shot++)
        {
            FixedVector2 landed = CombatScatter.Apply(shooter, aim, weapon, targetSizeClass: 3);
            widest = Math.Max(widest, Math.Abs(CombatGeometry.ToPixels(landed.X) - 400));
        }

        Assert.InRange(widest, 9, 16);
    }

    /// <summary>
    /// Lifts a lobbed shell off the ground and lands it again on its impact point.
    /// </summary>
    [Fact]
    public void ABallisticShellRisesAndFalls()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, GrenadierDefinitionId, ownerId: 1, pixelX: 200, pixelY: 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 360, pixelY: 300);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        var combat = new CombatSystem(map);

        CombatTestTiming.FireNext(combat, attacker);
        Projectile shell = Assert.Single(map.Entities.OfType<Projectile>());
        Assert.Equal(ProjectileKind.Arc, WeaponCatalog.Get(shell.WeaponId).Kind);
        Assert.True(shell.ApexHeightInPixels > 0);
        Assert.Equal(0, shell.HeightInPixels);

        var heights = new List<int>();
        while (map.Entities.Contains(shell))
        {
            heights.Add(shell.HeightInPixels);
            combat.AdvanceTick();
        }

        Assert.True(heights.Max() > 0, "The shell never left the ground.");
        Assert.True(heights.Max() <= shell.ApexHeightInPixels);
        Assert.Equal(0, heights[0]);
        Assert.Equal(shell.TargetPosition, shell.Position);
        Assert.Equal(shell.ImpactHeightInPixels, shell.HeightInPixels);
    }

    /// <summary>
    /// Follows a moving target instead of flying to where it used to be.
    /// </summary>
    [Fact]
    public void AGuidedShotSteersTowardsItsTarget()
    {
        var map = CreateMap();
        Infantry attacker = AddUnit(map, RocketLauncherDefinitionId, ownerId: 1, pixelX: 200, pixelY: 300);
        Infantry victim = AddUnit(map, GunnerDefinitionId, ownerId: 2, pixelX: 380, pixelY: 300);
        attacker.AssignAction(UnitActionKind.Attack, victim.Id, victim.Position);
        var combat = new CombatSystem(map);

        CombatTestTiming.FireNext(combat, attacker);
        Projectile rocket = Assert.Single(map.Entities.OfType<Projectile>());
        Assert.Equal(ProjectileKind.Homing, WeaponCatalog.Get(rocket.WeaponId).Kind);
        FixedVector2 originalAim = rocket.TargetPosition;

        victim.ApplyMovement(
            FixedVector2.FromPixels(380, 380),
            FixedVector2.Zero,
            victim.BodyAngle);
        combat.AdvanceTick();

        Assert.NotEqual(originalAim, rocket.TargetPosition);
        Assert.Equal(victim.Position, rocket.TargetPosition);
    }

    /// <summary>
    /// Turns a turret towards its target one step at a time and never overshoots.
    /// </summary>
    [Fact]
    public void TurretsRotateTowardsTheirTarget()
    {
        const int step = TurretController.RotationStepPerTick;

        Assert.Equal(0, TurretController.Rotate(0, 0));

        // The turret always takes the shorter way round: clockwise below half a turn,
        // counter-clockwise above it.
        Assert.Equal(step, TurretController.Rotate(0, 120));
        Assert.Equal(256 - step, TurretController.Rotate(0, 136));

        // A target already within one step is reached exactly, never overshot.
        Assert.Equal(200, TurretController.Rotate((byte)(200 - step), 200));
        Assert.Equal(2, TurretController.Rotate((byte)(2 - step + 256), 2));

        // A full half turn takes as many ticks as the step needs to cover 128 units.
        byte angle = 0;
        int ticks = 0;
        while (angle != 128 && ticks < 64)
        {
            angle = TurretController.Rotate(angle, 128);
            ticks++;
        }

        Assert.Equal(128, angle);
        Assert.Equal((128 + step - 1) / step, ticks);
    }

    /// <summary>Creates an empty open map with a fixed seed.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260822);
        return map;
    }

    /// <summary>Adds one infantry unit at a pixel position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddUnit(GameMap map, int definitionId, int ownerId, int pixelX, int pixelY)
    {
        var unit = new Infantry(
            FixedVector2.FromPixels(pixelX, pixelY),
            maximumHitPoints: 450,
            ownerId,
            definitionId,
            spriteId: 212);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adds one detonating shell at a pixel position.</summary>
    /// <param name="map">The map receiving the shell.</param>
    /// <param name="weaponId">The weapon that fired it.</param>
    /// <param name="pixelX">The horizontal world pixel.</param>
    /// <param name="pixelY">The vertical world pixel.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The added shell.</returns>
    private static Projectile AddShell(
        GameMap map,
        int weaponId,
        int pixelX,
        int pixelY,
        int ownerId)
    {
        WeaponDefinition weapon = WeaponCatalog.Get(weaponId);
        int[] damage = Enum.GetValues<DamageClass>().Select(weapon.GetDefaultBaseDamage).ToArray();
        var shell = new Projectile(
            FixedVector2.FromPixels(pixelX, pixelY),
            ownerId,
            spriteId: 0,
            weaponId,
            shooterId: Guid.NewGuid(),
            targetEntityId: Guid.Empty,
            FixedVector2.FromPixels(pixelX, pixelY),
            damage);
        map.AddEntity(shell);
        return shell;
    }
}
