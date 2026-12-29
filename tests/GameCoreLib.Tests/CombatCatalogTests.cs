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

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks the built-in combat tables against expected values.</summary>
public sealed class CombatCatalogTests
{
    /// <summary>The Remnants machine gunner, whose values the design document quotes.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Mechanoids lightning generator, the highest-tier beam tower.</summary>
    private const int LightningGeneratorDefinitionId = 114;

    /// <summary>Covers every weapon identifier, including effects triggered directly by the simulation.</summary>
    /// <remarks>
    /// Weapons one through three belong to no unit and no module — an aircraft crash and the
    /// two sizes of demolition charge — so they appear in neither the rating data nor the
    /// sprite analysis and are read from the combat analysis instead.
    /// </remarks>
    [Fact]
    public void WeaponCatalogCoversTheExpectedIdentifiers()
    {
        int[] ids = WeaponCatalog.All.Select(weapon => weapon.WeaponId).ToArray();

        Assert.Equal(Enumerable.Range(0, 90), ids);

        WeaponDefinition crash = WeaponCatalog.Get(WeaponCatalog.AircraftCrashWeaponId);
        Assert.Equal(1800, crash.GetDefaultBaseDamage(DamageClass.Infantry));
        Assert.Equal(64, crash.SplashRadiusInPixels);
        Assert.Equal(-1, crash.FlightSpriteId);
        Assert.True(crash.AlwaysDamagesArea);

        Assert.Equal(
            2500,
            WeaponCatalog.Get(WeaponCatalog.SmallDemolitionWeaponId).GetDefaultBaseDamage(DamageClass.Aircraft));
        Assert.Equal(
            80,
            WeaponCatalog.Get(WeaponCatalog.LargeDemolitionWeaponId).SplashRadiusInPixels);
    }

    /// <summary>Preserves movement parameters for each projectile family.</summary>
    [Fact]
    public void WeaponCatalogContainsTheOriginalFlightParameters()
    {
        Assert.Equal(
            new ProjectileFlightParameters(0, 0, 1024),
            WeaponCatalog.Get(5).FlightParameters);
        Assert.Equal(
            new ProjectileFlightParameters(0, 0, 512),
            WeaponCatalog.Get(33).FlightParameters);
        Assert.Equal(
            new ProjectileFlightParameters(0, 0, 1792),
            WeaponCatalog.Get(38).FlightParameters);
        Assert.Equal(
            new ProjectileFlightParameters(0, 0, 0),
            WeaponCatalog.Get(42).FlightParameters);

        foreach (int weaponId in new[] { 28, 31, 37, 69 })
        {
            WeaponDefinition salvo = WeaponCatalog.Get(weaponId);
            Assert.Equal(0, salvo.RawFlightSpeed);
            Assert.Equal(new ProjectileFlightParameters(0, 31, 26), salvo.FlightParameters);
        }

        foreach (int weaponId in new[] { 62, 64, 66 })
        {
            WeaponDefinition bomb = WeaponCatalog.Get(weaponId);
            Assert.Equal(512, bomb.RawFlightSpeed);
            Assert.Equal(new ProjectileFlightParameters(16, -14, 1536), bomb.FlightParameters);
        }

        Assert.Equal(320, WeaponCatalog.Get(79).RawFlightSpeed);
    }

    /// <summary>
    /// Covers all 159 entity definitions, and every weapon they refer to exists.
    /// </summary>
    [Fact]
    public void CombatDefinitionCatalogIsComplete()
    {
        Assert.Equal(159, CombatDefinitionCatalog.All.Count);
        Assert.Equal(
            Enumerable.Range(0, 159),
            CombatDefinitionCatalog.All.Select(definition => definition.DefinitionId));
        Assert.Equal(68, CombatDefinitionCatalog.All.Count(definition => definition.IsArmed));

        foreach (CombatDefinition definition in CombatDefinitionCatalog.All)
        {
            Assert.All(
                CombatDefinitionCatalog.GetWeapons(definition),
                weapon => Assert.Contains(weapon.WeaponId, definition.WeaponIds));
        }
    }

    /// <summary>
    /// Reproduces the machine gunner values quoted in the design document.
    /// </summary>
    [Fact]
    public void MachineGunnerMatchesTheAnalysis()
    {
        CombatDefinition gunner = CombatDefinitionCatalog.Get(GunnerDefinitionId);

        Assert.Equal(DamageClass.Infantry, gunner.TargetClass);
        Assert.Equal(0, CombatBalance.Default.GetArmorPercent(gunner.DefinitionId));
        Assert.Equal(60, gunner.AccuracyPercent);
        Assert.Equal(153, gunner.Accuracy);
        Assert.Equal(0, gunner.DefaultBaseArmor);
        Assert.Equal(12, gunner.SightRangeInTiles);
        Assert.Equal(176, gunner.MaximumRangeInPixels);
        Assert.Equal(0, gunner.MinimumRangeInPixels);
        Assert.Equal(3, gunner.ShotsPerVolley);
        Assert.Equal(1, gunner.FireDelayTicks);
        Assert.Equal(34, gunner.ReloadTicks);
        Assert.Equal(6, gunner.TargetAcquisitionRangeInTiles);
        Assert.False(gunner.HasTurret);

        WeaponDefinition weapon = Assert.Single(CombatDefinitionCatalog.GetWeapons(gunner));
        Assert.Equal(4, weapon.WeaponId);
        Assert.Equal(ProjectileKind.Hitscan, weapon.Kind);
        Assert.Equal(50, weapon.GetDefaultBaseDamage(DamageClass.Infantry));
        Assert.Equal(10, weapon.GetDefaultBaseDamage(DamageClass.Vehicle));
        Assert.Equal(5, weapon.GetDefaultBaseDamage(DamageClass.Building));
        Assert.Equal(10, weapon.GetDefaultBaseDamage(DamageClass.Aircraft));
        Assert.Equal(WeaponFlags.RedirectToBlocker, weapon.Flags);
        Assert.Equal(5, weapon.ImpactSpriteId);
        Assert.Equal(7, weapon.ImpactAnimationIndex);
        Assert.Equal(4, weapon.ImpactFrameCount);
    }

    /// <summary>
    /// Gives the four beam weapons a colour style and no flight sprite.
    /// </summary>
    /// <remarks>
    /// The beam is drawn as a polyline at run time, so the MOBD archive holds nothing for it;
    /// only the shared impact effect is a sprite.
    /// </remarks>
    [Fact]
    public void BeamWeaponsCarryAColourStyleButNoFlightSprite()
    {
        WeaponDefinition[] beams = WeaponCatalog.All
            .Where(weapon => weapon.Kind == ProjectileKind.Beam)
            .ToArray();

        Assert.Equal(4, beams.Length);
        Assert.Equal([0, 1, 2, 3], beams.Select(beam => beam.BeamStyle).Order());
        Assert.All(beams, beam => Assert.Equal(-1, beam.FlightSpriteId));
        Assert.All(beams, beam => Assert.Equal(104, beam.ImpactSpriteId));
        Assert.All(beams, beam => Assert.Equal(54, beam.ImpactAnimationIndex));

        CombatDefinition generator = CombatDefinitionCatalog.Get(LightningGeneratorDefinitionId);
        WeaponDefinition weapon = Assert.Single(CombatDefinitionCatalog.GetWeapons(generator));
        Assert.Equal(ProjectileKind.Beam, weapon.Kind);
        Assert.Equal(2, weapon.BeamStyle);
        Assert.Equal(352, generator.MaximumRangeInPixels);

        Assert.All(
            WeaponCatalog.All.Where(weapon => weapon.Kind != ProjectileKind.Beam),
            weapon => Assert.Equal(-1, weapon.BeamStyle));
    }

    /// <summary>Reduces the five accuracy values to the whole percentages they encode.</summary>
    [Fact]
    public void AccuracyValuesAreWholePercentages()
    {
        int[] values = CombatDefinitionCatalog.All
            .Where(definition => definition.IsArmed)
            .Select(definition => definition.AccuracyPercent)
            .Distinct()
            .Order()
            .ToArray();

        Assert.Equal([60, 70, 80, 90, 100], values);
    }

    /// <summary>Treats a zero volley count as one shot.</summary>
    [Fact]
    public void EveryVolleyFiresAtLeastOneShot()
    {
        Assert.All(CombatDefinitionCatalog.All, definition => Assert.True(definition.ShotsPerVolley >= 1));
        Assert.All(CombatDefinitionCatalog.All, definition => Assert.True(definition.FireDelayTicks >= 1));
        Assert.All(CombatDefinitionCatalog.All, definition => Assert.True(definition.ReloadTicks >= 1));
    }

    /// <summary>
    /// Keeps armour within the percentage range the damage formula expects.
    /// </summary>
    [Fact]
    public void ArmourStaysWithinItsPercentageRange()
    {
        Assert.All(
            CombatDefinitionCatalog.All,
            definition => Assert.InRange(
                CombatBalance.Default.GetArmorPercent(definition.DefinitionId),
                0,
                VeterancyTables.MaximumArmorPercent));
        Assert.All(
            CombatDefinitionCatalog.All,
            definition => Assert.InRange(definition.SizeClass, 0, 3));
    }

    /// <summary>
    /// Shares the identifier space with the unit and building catalogs.
    /// </summary>
    /// <remarks>
    /// This is what lets the combat table be attached without a mapping table, so a change to
    /// either catalog has to fail here rather than silently arming the wrong unit.
    /// </remarks>
    [Fact]
    public void IdentifiersMatchTheUnitAndBuildingCatalogs()
    {
        foreach (UnitDefinition unit in UnitDefinitionCatalog.All)
        {
            Assert.True(
                CombatDefinitionCatalog.TryGet(unit.DefinitionId, out CombatDefinition? combat),
                $"Unit {unit.DefinitionId} has no combat definition.");
            Assert.Equal(unit.CanAttack, combat.IsArmed);
        }

        foreach (BuildingDefinition building in BuildingDefinitionCatalog.All
            .Where(definition => definition.Family == BuildingFamily.Tower))
        {
            Assert.True(
                CombatDefinitionCatalog.TryGet(building.Id, out CombatDefinition? combat),
                $"Tower {building.Id} has no combat definition.");
            Assert.True(combat.IsArmed, $"Tower {building.Id} carries no weapon.");
        }
    }

    /// <summary>
    /// Rejects a damage class outside the five the damage vector defines.
    /// </summary>
    [Fact]
    public void UnknownDamageClassesAreRejected()
    {
        WeaponDefinition weapon = WeaponCatalog.Get(4);

        Assert.Throws<ArgumentOutOfRangeException>(() => weapon.GetDefaultBaseDamage((DamageClass)7));
        Assert.Throws<InvalidOperationException>(() => weapon.GetFlightAnimationIndex(0));
    }

    /// <summary>
    /// Selects a flight animation per direction wherever a weapon declares a bank.
    /// </summary>
    [Fact]
    public void DirectionalWeaponsResolveEveryDirection()
    {
        WeaponDefinition[] directional = WeaponCatalog.All
            .Where(weapon => weapon.HasFlightDirectionBank)
            .ToArray();

        Assert.NotEmpty(directional);
        foreach (WeaponDefinition weapon in directional)
        {
            Assert.Equal(-1, weapon.FlightAnimationIndex);
            Assert.True(weapon.Flags.HasFlag(WeaponFlags.DirectionalFlightSprite));
            for (int direction = 0; direction < 16; direction++)
            {
                Assert.True(weapon.GetFlightAnimationIndex(direction) >= 0);
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => weapon.GetFlightAnimationIndex(16));
        }
    }
}
