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
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies how the open configurator reacts to a chassis change.
/// </summary>
public sealed class GameSidebarPrototypeStateTests
{
    private const int SmallChassis = 38;
    private const int LargeChassis = 40;
    private const int Radar = 9;
    private const int SmallCarrier = 0;
    private static readonly int[] SupportModules = [33, 34, 36, 37, 35];

    /// <summary>
    /// Drops the support modules from the bottom of the shared column upwards.
    /// </summary>
    [Fact]
    public void SmallerChassisDropsTheSupportModulesFromTheBottomUp()
    {
        GameSidebarPrototypeState state = CreateFullyLoadedLargeChassis();

        state.SelectChassis(SmallChassis, SupportModules, SmallCarrier);

        Assert.Equal(PrototypeChassisSize.Small, state.Configuration.ChassisSize);
        Assert.True(state.Configuration.HasSupportModule(33));
        Assert.True(state.Configuration.HasSupportModule(34));
        Assert.False(state.Configuration.HasSupportModule(36));
        Assert.False(state.Configuration.HasSupportModule(37));
        Assert.False(state.Configuration.HasSupportModule(35));
        Assert.Equal(Radar, state.Configuration.WeaponIndex);
        Assert.Equal(0, state.Configuration.RemainingLoadCapacity);
    }

    /// <summary>
    /// Falls back to the preselected weapon once dropping every module is not enough.
    /// </summary>
    [Fact]
    public void SmallerChassisFallsBackToThePreselectedWeapon()
    {
        var state = new GameSidebarPrototypeState();
        state.Open(Guid.NewGuid(), LargeChassis, weaponIndex: 12);

        state.SelectChassis(SmallChassis, SupportModules, SmallCarrier);

        Assert.Equal(SmallCarrier, state.Configuration.WeaponIndex);
        Assert.True(state.Configuration.IsWithinLoadCapacity);
    }

    /// <summary>
    /// Keeps a design untouched when the new chassis still carries it.
    /// </summary>
    [Fact]
    public void LargerChassisKeepsEveryMountedModule()
    {
        var state = new GameSidebarPrototypeState();
        state.Open(Guid.NewGuid(), SmallChassis, Radar);
        state.ToggleSupportModule(33);

        state.SelectChassis(LargeChassis, SupportModules, SmallCarrier);

        Assert.True(state.Configuration.HasSupportModule(33));
        Assert.Equal(Radar, state.Configuration.WeaponIndex);
    }

    /// <summary>
    /// Keeps the configurator open while its factory still offers one.
    /// </summary>
    [Fact]
    public void AvailableConfiguratorStaysOpen()
    {
        var state = new GameSidebarPrototypeState();
        Guid factoryId = Guid.NewGuid();
        state.Open(factoryId, SmallChassis, Radar);

        state.CloseIfUnavailable([CreateColumn(factoryId, isConfiguratorAvailable: true)]);

        Assert.Equal(factoryId, state.OpenFactoryId);
    }

    /// <summary>
    /// Closes the configurator when the weapons research is lost but the column stays.
    /// </summary>
    [Fact]
    public void ConfiguratorClosesWithoutWeapons()
    {
        var state = new GameSidebarPrototypeState();
        Guid factoryId = Guid.NewGuid();
        state.Open(factoryId, SmallChassis, Radar);

        state.CloseIfUnavailable([CreateColumn(factoryId, isConfiguratorAvailable: false)]);

        Assert.False(state.IsOpen);
    }

    /// <summary>
    /// Closes the configurator when its factory has no column anymore.
    /// </summary>
    [Fact]
    public void ConfiguratorClosesWithItsFactory()
    {
        var state = new GameSidebarPrototypeState();
        state.Open(Guid.NewGuid(), SmallChassis, Radar);

        state.CloseIfUnavailable([CreateColumn(Guid.NewGuid(), isConfiguratorAvailable: true)]);

        Assert.False(state.IsOpen);
    }

    /// <summary>
    /// Creates one factory column without saved designs.
    /// </summary>
    /// <param name="factoryId">The factory owning the column.</param>
    /// <param name="isConfiguratorAvailable">Whether the configurator can assemble a design.</param>
    /// <returns>The column.</returns>
    private static GameSidebarPrototypeColumn CreateColumn(Guid factoryId, bool isConfiguratorAvailable) =>
        new(factoryId, ColumnNumber: 1, FactoryUpgradeLevel: 1, isConfiguratorAvailable, Designs: []);

    /// <summary>
    /// Creates a large chassis carrying a radar and all five support modules.
    /// </summary>
    /// <returns>The configurator state with no remaining load capacity.</returns>
    private static GameSidebarPrototypeState CreateFullyLoadedLargeChassis()
    {
        var state = new GameSidebarPrototypeState();
        state.Open(Guid.NewGuid(), LargeChassis, Radar);
        foreach (int moduleIndex in SupportModules)
        {
            Assert.True(state.ToggleSupportModule(moduleIndex));
        }

        Assert.Equal(0, state.Configuration.RemainingLoadCapacity);
        return state;
    }
}
