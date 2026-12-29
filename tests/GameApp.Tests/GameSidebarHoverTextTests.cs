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

using GameApp.Sidebar;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies text created for sidebar hover popups.</summary>
public sealed class GameSidebarHoverTextTests
{
    /// <summary>Formats a regular product as name followed by cost.</summary>
    [Fact]
    public void ProductTextContainsOriginalNameAndCost()
    {
        Assert.Equal(
            "Machine Gunner 100",
            GameSidebarHoverText.GetProductText(ProductionDefinitionCatalog.Get(6)));
    }

    /// <summary>Names the faction's own buildings on the dimmed prototype button.</summary>
    /// <param name="faction">The local player's faction.</param>
    /// <param name="expected">The expected complete popup text.</param>
    [Theory]
    [InlineData(
        GameSpriteFaction.Remnants,
        "Prototypes: Research Lab upgrades Machine Shop and Armoury to level 1")]
    [InlineData(
        GameSpriteFaction.Ashborn,
        "Prototypes: Alchemy Hall upgrades Beast Enclosure and Forge to level 1")]
    [InlineData(
        GameSpriteFaction.Mechanoids,
        "Prototypes: Logic Core upgrades Macrounit Factory and Weapon Control to level 1")]
    public void PrototypeRequirementNamesTheBuildingsOfTheFaction(GameSpriteFaction faction, string expected)
    {
        Assert.Equal(expected, GameSidebarHoverText.GetPrototypeRequirementText(faction));
    }

    /// <summary>Formats a prototype module as name, cost, and weight.</summary>
    [Fact]
    public void ModuleTextContainsNameCostAndWeight()
    {
        Assert.Equal(
            "Speed 100 1",
            GameSidebarHoverText.GetModuleText(PrototypeModuleCatalog.Get(33)));
    }

    /// <summary>Appends the role of an upper assembly to its module text.</summary>
    /// <param name="moduleIndex">The module-table index of the assembly.</param>
    /// <param name="expected">The expected complete popup text.</param>
    [Theory]
    [InlineData(0, "Small APC 200 5 Transport 5")]
    [InlineData(3, "Large APC 400 10 Transport 10")]
    [InlineData(6, "Repair 1500 7 Repair")]
    [InlineData(9, "Radar 200 3 Radar")]
    [InlineData(12, "Artillery 3000 10 Weapon 12")]
    [InlineData(21, "Stealth Turret 700 8 Jammer")]
    [InlineData(25, "Frenzy 800 8 Frenzy")]
    [InlineData(26, "Shield Generator 800 8 Shield")]
    public void WeaponModuleTextNamesItsRole(int moduleIndex, string expected) =>
        Assert.Equal(
            expected,
            GameSidebarHoverText.GetModuleText(PrototypeModuleCatalog.Get(moduleIndex)));

    /// <summary>Spells out the mounted support modules, which the slot icon alone cannot show.</summary>
    [Fact]
    public void DesignTextNamesItsSupportModules()
    {
        var configuration = new PrototypeConfiguration(
            chassisSize: PrototypeChassisSize.Small,
            weaponIndex: 0,
            supportModules: PrototypeSupportModules.Speed | PrototypeSupportModules.Armor);
        var design = new PrototypeDesign(0, configuration);

        Assert.Equal(
            "Small / Small APC +Speed +Armor 800",
            GameSidebarHoverText.GetDesignText(design));
    }

    /// <summary>Keeps a design without support modules short.</summary>
    [Fact]
    public void DesignTextWithoutSupportModulesNamesChassisAndWeapon()
    {
        var design = new PrototypeDesign(0, new PrototypeConfiguration(PrototypeChassisSize.Small, 0));

        Assert.Equal("Small / Small APC 500", GameSidebarHoverText.GetDesignText(design));
    }
}
