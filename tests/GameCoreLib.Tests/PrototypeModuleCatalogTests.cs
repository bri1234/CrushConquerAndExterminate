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

using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the modular vehicle catalog.</summary>
public sealed class PrototypeModuleCatalogTests
{
    /// <summary>
    /// Verifies the table layout of weapons, support modules, and chassis.
    /// </summary>
    [Fact]
    public void CatalogFollowsTheOriginalTableLayout()
    {
        Assert.Equal(41, PrototypeModuleCatalog.All.Count);
        Assert.Equal(
            Enumerable.Range(0, 41),
            PrototypeModuleCatalog.All.Select(module => module.Index));
        Assert.Equal(33, PrototypeModuleCatalog.All.Count(module =>
            module.Kind == PrototypeModuleKind.Weapon));
        Assert.Equal(5, PrototypeModuleCatalog.All.Count(module =>
            module.Kind == PrototypeModuleKind.Support));
        Assert.Equal(3, PrototypeModuleCatalog.All.Count(module =>
            module.Kind == PrototypeModuleKind.Chassis));
    }

    /// <summary>
    /// Verifies the economy values of one weapon, one support module, and one chassis.
    /// </summary>
    [Fact]
    public void ModuleRecordsCarryTheOriginalEconomyValues()
    {
        PrototypeModule radar = PrototypeModuleCatalog.Get(9);
        Assert.Equal("Radar", radar.Name);
        Assert.Equal(3, radar.Weight);
        Assert.Equal(200, radar.Cost);
        Assert.Equal(10, radar.ProductionTimeSeconds);
        Assert.Equal(61, radar.SidebarIconIndex);
        Assert.Equal(1, radar.SortKey);
        Assert.Equal(PrototypeSupportModules.None, radar.SupportModule);

        PrototypeModule speed = PrototypeModuleCatalog.Get(33);
        Assert.Equal("Speed", speed.Name);
        Assert.Equal(1, speed.Weight);
        Assert.Equal(100, speed.Cost);
        Assert.Equal(5, speed.ProductionTimeSeconds);
        Assert.Equal(72, speed.SidebarIconIndex);
        Assert.Equal(5, speed.SortKey);
        Assert.Equal(PrototypeSupportModules.Speed, speed.SupportModule);

        PrototypeModule large = PrototypeModuleCatalog.Get(40);
        Assert.Equal("Large", large.Name);
        Assert.Equal(10, large.Weight);
        Assert.Equal(1000, large.Cost);
        Assert.Equal(30, large.ProductionTimeSeconds);
        Assert.Equal(71, large.SidebarIconIndex);
    }

    /// <summary>
    /// Verifies that the five support modules carry the documented configuration bits.
    /// </summary>
    [Fact]
    public void SupportModulesCarryTheInstanceConfigurationBits()
    {
        Assert.Equal(
            [
                PrototypeSupportModules.Speed,
                PrototypeSupportModules.Armor,
                PrototypeSupportModules.SelfRepair,
                PrototypeSupportModules.Stealth,
                PrototypeSupportModules.Demolition,
            ],
            PrototypeModuleCatalog.All
                .Where(module => module.Kind == PrototypeModuleKind.Support)
                .Select(module => module.SupportModule));
    }

    /// <summary>
    /// Verifies the mapping between weapon groups, faction variants, and table indices.
    /// </summary>
    [Fact]
    public void WeaponGroupsResolveTheFactionVariant()
    {
        Assert.Equal(0, PrototypeModuleCatalog.GetWeaponIndex(0, GameSpriteFaction.Remnants));
        Assert.Equal(1, PrototypeModuleCatalog.GetWeaponIndex(0, GameSpriteFaction.Ashborn));
        Assert.Equal(2, PrototypeModuleCatalog.GetWeaponIndex(0, GameSpriteFaction.Mechanoids));
        Assert.Equal(30, PrototypeModuleCatalog.GetWeaponIndex(10, GameSpriteFaction.Remnants));
        Assert.Equal(8, PrototypeModuleCatalog.GetWeaponGroup(26));
        Assert.Equal("Spirit Arrow Turret", PrototypeModuleCatalog.Get(
            PrototypeModuleCatalog.GetWeaponIndex(7, GameSpriteFaction.Ashborn)).Name);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeModuleCatalog.GetWeaponIndex(11, GameSpriteFaction.Remnants));
        Assert.Throws<ArgumentOutOfRangeException>(() => PrototypeModuleCatalog.GetWeaponGroup(38));
    }

    /// <summary>
    /// Verifies the mapping between chassis sizes and table indices.
    /// </summary>
    [Fact]
    public void ChassisSizesResolveTheTableIndex()
    {
        Assert.Equal(38, PrototypeModuleCatalog.GetChassisIndex(PrototypeChassisSize.Small));
        Assert.Equal(40, PrototypeModuleCatalog.GetChassisIndex(PrototypeChassisSize.Large));
        Assert.Equal(PrototypeChassisSize.Medium, PrototypeModuleCatalog.GetChassisSize(39));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeModuleCatalog.GetChassisIndex((PrototypeChassisSize)3));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeModuleCatalog.GetChassisSize(37));
        Assert.Throws<ArgumentOutOfRangeException>(() => PrototypeModuleCatalog.Get(41));
        Assert.False(PrototypeModuleCatalog.TryGet(41, out _));
    }
}
