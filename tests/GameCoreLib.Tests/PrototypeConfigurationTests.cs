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
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the composition rules and the configuration word of one prototype design.
/// </summary>
public sealed class PrototypeConfigurationTests
{
    /// <summary>
    /// Verifies that the configurator sums only module-table values.
    /// </summary>
    [Fact]
    public void CostAndProductionTimeSumTheMountedModules()
    {
        var design = new PrototypeConfiguration(PrototypeChassisSize.Large, 9)
            .WithSupportModule(33, true)
            .WithSupportModule(37, true);
        Assert.Equal(1000 + 200 + 100 + 500, design.TotalCost);
        Assert.Equal(30 + 10 + 5 + 10, design.TotalProductionTimeSeconds);
        Assert.Equal(10, design.LoadCapacity);
        Assert.Equal(3 + 1 + 2, design.UsedWeight);
        Assert.Equal(4, design.RemainingLoadCapacity);
        Assert.True(design.IsWithinLoadCapacity);
    }

    /// <summary>
    /// Verifies the bit layout of the configuration word.
    /// </summary>
    [Fact]
    public void ConfigurationWordFollowsTheOriginalBitLayout()
    {
        Assert.Equal(0x8009, new PrototypeConfiguration(PrototypeChassisSize.Small, 9).ToConfigurationWord());
        Assert.Equal(0x804C, new PrototypeConfiguration(PrototypeChassisSize.Medium, 12).ToConfigurationWord());
        Assert.Equal(
            0xC489,
            new PrototypeConfiguration(PrototypeChassisSize.Large, 9)
                .WithSupportModule(33, true)
                .WithSupportModule(37, true)
                .ToConfigurationWord());
    }

    /// <summary>
    /// Verifies that a configuration word restores the identical design.
    /// </summary>
    [Fact]
    public void ConfigurationWordRestoresTheDesign()
    {
        var design = new PrototypeConfiguration(
            PrototypeChassisSize.Large,
            26,
            PrototypeSupportModules.Armor);
        PrototypeConfiguration restored =
            PrototypeConfiguration.FromConfigurationWord(design.ToConfigurationWord());
        Assert.Equal(design, restored);
        Assert.Equal(PrototypeChassisSize.Large, restored.ChassisSize);
        Assert.Equal(PrototypeSupportModules.Armor, restored.SupportModules);
        Assert.True(restored.HasSupportModule(34));
        Assert.False(restored.HasSupportModule(33));
    }

    /// <summary>
    /// Verifies that malformed configuration words are rejected.
    /// </summary>
    [Fact]
    public void MalformedConfigurationWordsAreRejected()
    {
        Assert.False(PrototypeConfiguration.TryFromConfigurationWord(0x0009, out _));
        Assert.False(PrototypeConfiguration.TryFromConfigurationWord(0x80C9, out _));
        Assert.False(PrototypeConfiguration.TryFromConfigurationWord(0x8021, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeConfiguration.FromConfigurationWord(0x0009));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrototypeConfiguration((PrototypeChassisSize)9, 9));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrototypeConfiguration(PrototypeChassisSize.Small, 38));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PrototypeConfiguration(
            PrototypeChassisSize.Small,
            9,
            (PrototypeSupportModules)0x0100));
    }

    /// <summary>
    /// Verifies the load-capacity check of a weapon exchange.
    /// </summary>
    [Fact]
    public void WeaponExchangeRespectsTheLoadCapacity()
    {
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);
        Assert.Equal(2, design.RemainingLoadCapacity);
        Assert.True(design.CanSelectWeapon(0));
        Assert.False(design.CanSelectWeapon(3));
        Assert.True(new PrototypeConfiguration(PrototypeChassisSize.Large, 9).CanSelectWeapon(3));
    }

    /// <summary>
    /// Verifies the load-capacity check of the support modules.
    /// </summary>
    [Fact]
    public void SupportModulesRespectTheLoadCapacity()
    {
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);
        Assert.True(design.CanEnableSupportModule(35));
        design = design.WithSupportModule(35, true);
        Assert.Equal(0, design.RemainingLoadCapacity);
        Assert.False(design.CanEnableSupportModule(33));
        Assert.True(design.CanEnableSupportModule(35));
        design = design.WithSupportModule(35, false);
        Assert.True(design.CanEnableSupportModule(33));
        Assert.Empty(design.GetSupportModules());
    }

    /// <summary>
    /// Verifies that a chassis exchange may leave the design over its load capacity.
    /// </summary>
    [Fact]
    public void ChassisExchangeCanExceedTheLoadCapacity()
    {
        PrototypeConfiguration design = new PrototypeConfiguration(PrototypeChassisSize.Large, 12)
            .WithChassis(PrototypeChassisSize.Small);
        Assert.Equal(PrototypeChassisSize.Small, design.ChassisSize);
        Assert.Equal(-5, design.RemainingLoadCapacity);
        Assert.False(design.IsWithinLoadCapacity);
    }

    /// <summary>Verifies that mounted support modules keep the marker order.</summary>
    [Fact]
    public void SupportModulesKeepTheOriginalOrder()
    {
        PrototypeConfiguration design = new PrototypeConfiguration(PrototypeChassisSize.Large, 9)
            .WithSupportModule(37, true)
            .WithSupportModule(34, true)
            .WithSupportModule(33, true);
        Assert.Equal(
            [33, 34, 37],
            design.GetSupportModules().Select(module => module.Index));
    }
}
