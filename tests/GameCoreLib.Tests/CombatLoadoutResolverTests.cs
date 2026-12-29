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
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the effective combat values of assembled modular vehicles.
/// </summary>
public sealed class CombatLoadoutResolverTests
{
    /// <summary>
    /// Verifies every offensive assembly against the module table.
    /// </summary>
    /// <param name="definitionId">The chassis entity definition carrying the assembly.</param>
    /// <param name="weaponIndex">The module-table index of the assembly.</param>
    /// <param name="weaponId">The expected weapon identifier.</param>
    /// <param name="maximumRange">The expected weapon range in pixels.</param>
    /// <param name="minimumRange">The expected dead zone in pixels.</param>
    /// <param name="shots">The expected number of shots per volley.</param>
    /// <param name="fireDelay">The expected delay between two shots, in ticks.</param>
    /// <param name="reload">The expected pause after a volley, in ticks.</param>
    [Theory]
    [InlineData(133, 12, 72, 384, 224, 1, 302, 302)]
    [InlineData(134, 13, 73, 384, 224, 1, 302, 302)]
    [InlineData(135, 14, 74, 384, 224, 1, 302, 302)]
    [InlineData(136, 15, 75, 320, 96, 1, 35, 35)]
    [InlineData(137, 16, 76, 320, 96, 1, 35, 35)]
    [InlineData(138, 17, 77, 320, 96, 1, 35, 35)]
    [InlineData(139, 18, 78, 288, 0, 1, 35, 35)]
    [InlineData(140, 19, 79, 80, 0, 1, 67, 67)]
    [InlineData(141, 20, 80, 288, 0, 1, 35, 35)]
    [InlineData(134, 22, 82, 256, 0, 5, 2, 51)]
    [InlineData(135, 23, 83, 256, 0, 1, 35, 35)]
    [InlineData(133, 24, 84, 320, 0, 1, 1, 61)]
    [InlineData(136, 27, 87, 320, 0, 1, 1, 61)]
    [InlineData(137, 28, 87, 320, 0, 1, 1, 61)]
    [InlineData(138, 29, 87, 320, 0, 1, 1, 61)]
    [InlineData(139, 30, 88, 384, 0, 1, 1, 201)]
    [InlineData(140, 31, 88, 384, 0, 1, 1, 201)]
    [InlineData(141, 32, 88, 384, 0, 1, 1, 201)]
    public void OffensiveAssemblySuppliesRangeAndTiming(
        int definitionId,
        int weaponIndex,
        int weaponId,
        int maximumRange,
        int minimumRange,
        int shots,
        int fireDelay,
        int reload)
    {
        CombatDefinition definition = Resolve(definitionId, weaponIndex);

        Assert.Equal([weaponId], definition.WeaponIds);
        Assert.Equal(maximumRange, definition.MaximumRangeInPixels);
        Assert.Equal(minimumRange, definition.MinimumRangeInPixels);
        Assert.Equal(shots, definition.ShotsPerVolley);
        Assert.Equal(fireDelay, definition.FireDelayTicks);
        Assert.Equal(reload, definition.ReloadTicks);
        Assert.True(definition.IsArmed);
        Assert.True(definition.HasUsableRange);
        Assert.True(definition.HasTurret);
    }

    /// <summary>
    /// Verifies that the roles without a weapon stay unarmed even though they have a range.
    /// </summary>
    /// <param name="definitionId">The chassis entity definition carrying the assembly.</param>
    /// <param name="weaponIndex">The module-table index of the assembly.</param>
    [Theory]
    [InlineData(133, 0)]
    [InlineData(134, 4)]
    [InlineData(135, 8)]
    [InlineData(136, 9)]
    [InlineData(133, 21)]
    [InlineData(137, 25)]
    [InlineData(141, 26)]
    public void SupportAssemblyStaysUnarmed(int definitionId, int weaponIndex)
    {
        CombatDefinition definition = Resolve(definitionId, weaponIndex);

        Assert.False(definition.IsArmed);
        Assert.Empty(definition.WeaponIds);
        Assert.Equal(32, definition.MaximumRangeInPixels);
    }

    /// <summary>
    /// Verifies that the chassis keeps every value describing it as a target.
    /// </summary>
    [Fact]
    public void AssemblyKeepsChassisDefenceValues()
    {
        CombatDefinition chassis = CombatDefinitionCatalog.Get(139);
        CombatDefinition definition = Resolve(139, 30);

        Assert.Equal(chassis.DefinitionId, definition.DefinitionId);
        Assert.Equal(chassis.TargetClass, definition.TargetClass);
        Assert.Equal(chassis.DefaultBaseArmor, definition.DefaultBaseArmor);
        Assert.Equal(chassis.AccuracyPercent, definition.AccuracyPercent);
        Assert.Equal(chassis.SightRangeInTiles, definition.SightRangeInTiles);
        Assert.Equal(chassis.SizeClass, definition.SizeClass);
    }

    /// <summary>
    /// Verifies that a bare chassis and a mismatched configuration stay on the chassis values.
    /// </summary>
    [Fact]
    public void MismatchedConfigurationFallsBackToChassis()
    {
        var ashbornWeapon = new PrototypeConfiguration(PrototypeChassisSize.Small, 13);

        Assert.True(CombatLoadoutResolver.TryResolve(133, 0, out CombatDefinition? bare));
        Assert.False(bare.IsArmed);
        Assert.True(CombatLoadoutResolver.TryResolve(
            133,
            ashbornWeapon.ToConfigurationWord(),
            out CombatDefinition? mismatched));
        Assert.False(mismatched.IsArmed);
    }

    /// <summary>
    /// Verifies that a regular unit keeps the values of its own definition.
    /// </summary>
    [Fact]
    public void RegularUnitKeepsItsOwnDefinition()
    {
        MobileEntity unit = CreateUnit(52, 0);

        Assert.True(CombatLoadoutResolver.TryResolve(unit, out CombatDefinition? definition));
        Assert.Same(CombatDefinitionCatalog.Get(52), definition);
    }

    /// <summary>
    /// Verifies that a built prototype reports the range of its mounted assembly.
    /// </summary>
    [Fact]
    public void BuiltPrototypeThreatensItsAssemblyRange()
    {
        var artillery = new PrototypeConfiguration(PrototypeChassisSize.Small, 12);
        MobileEntity unit = CreateUnit(133, artillery.ToConfigurationWord());

        Assert.Equal(12, CombatRange.GetRangeInTiles(unit));
        Assert.Equal(0, CombatRange.GetRangeInTiles(unit.DefinitionId));
    }

    /// <summary>
    /// Verifies that the mounted assembly is reported for a built prototype only.
    /// </summary>
    [Fact]
    public void UpperAssemblyBelongsToModularVehiclesOnly()
    {
        var radar = new PrototypeConfiguration(PrototypeChassisSize.Medium, 10);

        Assert.True(CombatLoadoutResolver.TryGetUpperAssembly(
            CreateUnit(137, radar.ToConfigurationWord()),
            out PrototypeWeaponDefinition? weapon));
        Assert.Equal(PrototypeWeaponRole.Radar, weapon.Role);
        Assert.False(CombatLoadoutResolver.TryGetUpperAssembly(CreateUnit(52, 0), out _));
    }

    /// <summary>Resolves the combat values of one chassis and assembly combination.</summary>
    /// <param name="definitionId">The chassis entity definition.</param>
    /// <param name="weaponIndex">The module-table index of the assembly.</param>
    /// <returns>The effective combat definition.</returns>
    private static CombatDefinition Resolve(int definitionId, int weaponIndex)
    {
        var configuration = new PrototypeConfiguration(
            PrototypeChassisResolver.GetChassisSize(definitionId),
            weaponIndex);
        Assert.True(CombatLoadoutResolver.TryResolve(
            definitionId,
            configuration.ToConfigurationWord(),
            out CombatDefinition? definition));
        return definition;
    }

    /// <summary>Creates one mobile unit with deterministic test identity.</summary>
    /// <param name="definitionId">The stable unit-definition identifier.</param>
    /// <param name="prototypeConfigurationWord">The configuration word, or zero.</param>
    /// <returns>The created mobile entity.</returns>
    private static MobileEntity CreateUnit(int definitionId, int prototypeConfigurationWord) =>
        UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            FixedVector2.Zero,
            ownerId: 1,
            new Guid("00000000-0000-0000-0000-000000000001"),
            armorUpgradeLevel: 0,
            prototypeConfigurationWord);
}
