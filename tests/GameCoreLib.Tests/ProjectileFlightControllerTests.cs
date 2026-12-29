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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the family-specific flight formulas.</summary>
public sealed class ProjectileFlightControllerTests
{
    /// <summary>Uses the vertical velocity instead of deriving an arbitrary height from range.</summary>
    [Fact]
    public void ArcApexComesFromTheDescriptor()
    {
        WeaponDefinition grenade = WeaponCatalog.Get(5);
        Projectile projectile = CreateProjectile(grenade, targetXInPixels: 160);

        ProjectileFlightController.Initialize(projectile, grenade, 0, 0);

        // At normal speed this flight spans 18 simulation ticks.
        Assert.Equal(18, projectile.TotalFlightTicks);
        Assert.Equal(53, projectile.ApexHeightInPixels);

        WeaponDefinition flatShell = WeaponCatalog.Get(42);
        Projectile flatProjectile = CreateProjectile(flatShell, targetXInPixels: 160);
        ProjectileFlightController.Initialize(flatProjectile, flatShell, 0, 0);

        Assert.Equal(0, flatProjectile.ApexHeightInPixels);
    }

    /// <summary>Flies a direct shot at twice its descriptor speed.</summary>
    [Fact]
    public void DirectShotsCoverTwoStepsPerOriginalTick()
    {
        // The cannon tower: 1536 world units per step, 320 pixels are 53 steps or 26 ticks.
        WeaponDefinition shell = WeaponCatalog.Get(47);
        Projectile projectile = CreateProjectile(shell, targetXInPixels: 320);

        ProjectileFlightController.Initialize(projectile, shell, 0, 0);

        Assert.Equal(1536, shell.RawFlightSpeed);
        Assert.Equal(18, projectile.TotalFlightTicks);
    }

    /// <summary>Verifies guided projectile travel distance before detonation.</summary>
    [Fact]
    public void GuidedShotsReachTheOriginalDistance()
    {
        const int podCannonWeaponId = 55;
        var map = new GameMap(40, 40);
        Projectile pod = CreateProjectile(WeaponCatalog.Get(podCannonWeaponId), targetXInPixels: 1000);
        map.AddEntity(pod);
        var projectiles = new ProjectileSystem(map, new DamageResolver(map));

        FixedVector2 lastPosition = pod.Position;
        for (int tick = 0; tick < 100 && map.Entities.Contains(pod); tick++)
        {
            lastPosition = pod.Position;
            projectiles.AdvanceTick();
        }

        Assert.DoesNotContain(pod, map.Entities);
        Assert.Equal(330 * CombatGeometry.WorldUnitsPerPixel, CombatGeometry.DistanceInWorldUnits(
            FixedVector2.Zero,
            lastPosition));
    }

    /// <summary>
    /// Keeps zero-speed salvo weapons in flight and accelerates them along their path.
    /// </summary>
    [Fact]
    public void SalvoArcUsesItsDedicatedAcceleration()
    {
        WeaponDefinition salvo = WeaponCatalog.Get(28);
        Projectile projectile = CreateProjectile(salvo, targetXInPixels: 160);
        ProjectileFlightController.Initialize(projectile, salvo, 0, 0);

        Assert.Equal(0, salvo.RawFlightSpeed);
        Assert.True(ProjectileFlightController.HasFlightPhase(salvo));
        Assert.True(projectile.TotalFlightTicks > 1);

        FixedVector2 first = ProjectileFlightController.GetNextPosition(projectile, salvo);
        projectile.AdvanceTo(first);
        FixedVector2 second = ProjectileFlightController.GetNextPosition(projectile, salvo);

        long firstStep = first.X.RawValue - projectile.LaunchPosition.X.RawValue;
        long secondStep = second.X.RawValue - first.X.RawValue;
        Assert.True(secondStep > firstStep);
        Assert.Equal(1, projectile.ApexHeightInPixels);
    }

    /// <summary>
    /// Gives the plasma projectile a lateral path instead of treating it as an ordinary arc.
    /// </summary>
    [Fact]
    public void PlasmaUsesItsOwnCurvedPath()
    {
        WeaponDefinition plasma = WeaponCatalog.Get(79);
        Projectile projectile = CreateProjectile(plasma, targetXInPixels: 160);
        ProjectileFlightController.Initialize(projectile, plasma, 0, 0);

        FixedVector2 next = ProjectileFlightController.GetNextPosition(projectile, plasma);

        Assert.True(next.X > projectile.LaunchPosition.X);
        Assert.True(next.Y > projectile.LaunchPosition.Y);
        Assert.Equal(0, projectile.ApexHeightInPixels);
    }

    /// <summary>Creates an uninitialized projectile for one horizontal test trajectory.</summary>
    /// <param name="weapon">The weapon whose path is being tested.</param>
    /// <param name="targetXInPixels">The horizontal impact coordinate.</param>
    /// <returns>The projectile at the origin.</returns>
    private static Projectile CreateProjectile(
        WeaponDefinition weapon,
        int targetXInPixels)
    {
        return new Projectile(
            FixedVector2.Zero,
            1,
            weapon.FlightSpriteId,
            weapon.WeaponId,
            Guid.Parse("10000000-0000-0000-0000-000000000001"),
            Guid.Empty,
            FixedVector2.FromPixels(targetXInPixels, 0),
            [0, 0, 0, 0, 0]);
    }
}
