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

using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the prototype module unlock lists of both contributing buildings.
/// </summary>
public sealed class PrototypeUnlockServiceTests
{
    /// <summary>
    /// Verifies the chassis and support modules of every vehicle-factory upgrade level.
    /// </summary>
    [Fact]
    public void FactoryLevelsUnlockChassisAndSupportModules()
    {
        Assert.Empty(PrototypeUnlockService.GetChassisAndSupportModules(0));
        Assert.Equal([38, 33], PrototypeUnlockService.GetChassisAndSupportModules(1));
        Assert.Equal([38, 33, 34, 36], PrototypeUnlockService.GetChassisAndSupportModules(2));
        Assert.Equal([38, 33, 34, 36, 39], PrototypeUnlockService.GetChassisAndSupportModules(3));
        Assert.Equal(
            [38, 33, 34, 36, 39, 40, 37],
            PrototypeUnlockService.GetChassisAndSupportModules(4));
        Assert.Equal(
            [38, 33, 34, 36, 39, 40, 37, 35],
            PrototypeUnlockService.GetChassisAndSupportModules(5));
    }

    /// <summary>
    /// Verifies the weapon modules of every weapons research level.
    /// </summary>
    [Fact]
    public void ResearchLevelsUnlockWeaponModules()
    {
        Assert.Empty(PrototypeUnlockService.GetWeaponModules(0, GameSpriteFaction.Remnants));
        Assert.Equal(
            [0, 9],
            PrototypeUnlockService.GetWeaponModules(1, GameSpriteFaction.Remnants));
        Assert.Equal(
            [1, 10, 19],
            PrototypeUnlockService.GetWeaponModules(2, GameSpriteFaction.Ashborn));
        Assert.Equal(
            [2, 11, 20, 8, 17],
            PrototypeUnlockService.GetWeaponModules(3, GameSpriteFaction.Mechanoids));
        Assert.Equal(
            [0, 9, 18, 6, 15, 3, 21, 12],
            PrototypeUnlockService.GetWeaponModules(4, GameSpriteFaction.Remnants));
        Assert.Equal(
            [0, 9, 18, 6, 15, 3, 21, 12, 24, 27, 30],
            PrototypeUnlockService.GetWeaponModules(5, GameSpriteFaction.Remnants));
    }

    /// <summary>Checks that artillery unlocks one level before the faction's special weapon.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 12, 24)]
    [InlineData(GameSpriteFaction.Ashborn, 13, 25)]
    [InlineData(GameSpriteFaction.Mechanoids, 14, 26)]
    public void ArtilleryRequiresFourWeaponsUpgrades(GameSpriteFaction faction, int artillery, int specialWeapon)
    {
        Assert.DoesNotContain(artillery, PrototypeUnlockService.GetWeaponModules(3, faction));

        var levelFour = PrototypeUnlockService.GetWeaponModules(4, faction);
        Assert.Contains(artillery, levelFour);
        Assert.DoesNotContain(specialWeapon, levelFour);

        Assert.Contains(specialWeapon, PrototypeUnlockService.GetWeaponModules(5, faction));
    }

    /// <summary>
    /// Verifies that thunder strike and LTA stay exclusive to the Remnants.
    /// </summary>
    [Fact]
    public void LastWeaponGroupsRemainRemnantsOnly()
    {
        Assert.Equal(
            [1, 10, 19, 7, 16, 4, 22, 13, 25],
            PrototypeUnlockService.GetWeaponModules(5, GameSpriteFaction.Ashborn));
        Assert.Equal(
            [2, 11, 20, 8, 17, 5, 23, 14, 26],
            PrototypeUnlockService.GetWeaponModules(5, GameSpriteFaction.Mechanoids));
        Assert.True(PrototypeUnlockService.IsUnlocked(27, 5, 5, GameSpriteFaction.Remnants));
        Assert.False(PrototypeUnlockService.IsUnlocked(28, 5, 5, GameSpriteFaction.Ashborn));
        Assert.False(PrototypeUnlockService.IsUnlocked(31, 5, 5, GameSpriteFaction.Mechanoids));
    }

    /// <summary>
    /// Verifies that the configurator stays hidden until both buildings contribute.
    /// </summary>
    [Fact]
    public void ConfiguratorNeedsChassisAndWeapons()
    {
        Assert.False(PrototypeUnlockService.IsConfiguratorAvailable(
            0,
            5,
            GameSpriteFaction.Remnants));
        Assert.False(PrototypeUnlockService.IsConfiguratorAvailable(
            5,
            0,
            GameSpriteFaction.Remnants));
        Assert.True(PrototypeUnlockService.IsConfiguratorAvailable(
            1,
            1,
            GameSpriteFaction.Remnants));
    }

    /// <summary>
    /// Verifies that the level named to the player is the lowest one that opens the configurator.
    /// </summary>
    /// <param name="faction">The producing faction.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void FirstConfiguratorLevelIsTheLowestThatOpensIt(GameSpriteFaction faction)
    {
        int level = PrototypeUnlockService.FirstConfiguratorLevel;

        Assert.True(PrototypeUnlockService.IsConfiguratorAvailable(level, level, faction));
        Assert.False(PrototypeUnlockService.IsConfiguratorAvailable(level - 1, level, faction));
        Assert.False(PrototypeUnlockService.IsConfiguratorAvailable(level, level - 1, faction));
    }

    /// <summary>
    /// Verifies that only unlocked modules pass the availability check.
    /// </summary>
    [Fact]
    public void UnlockCheckCoversBothBuildings()
    {
        Assert.True(PrototypeUnlockService.IsUnlocked(38, 1, 1, GameSpriteFaction.Ashborn));
        Assert.False(PrototypeUnlockService.IsUnlocked(39, 2, 1, GameSpriteFaction.Ashborn));
        Assert.True(PrototypeUnlockService.IsUnlocked(39, 3, 1, GameSpriteFaction.Ashborn));
        Assert.False(PrototypeUnlockService.IsUnlocked(35, 4, 5, GameSpriteFaction.Ashborn));
        Assert.True(PrototypeUnlockService.IsUnlocked(35, 5, 5, GameSpriteFaction.Ashborn));
        Assert.False(PrototypeUnlockService.IsUnlocked(19, 5, 1, GameSpriteFaction.Ashborn));
        Assert.True(PrototypeUnlockService.IsUnlocked(19, 5, 2, GameSpriteFaction.Ashborn));
    }

    /// <summary>
    /// Verifies that upgrade levels outside the supported range are rejected.
    /// </summary>
    [Fact]
    public void UpgradeLevelsOutsideTheMatchLimitAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeUnlockService.GetChassisAndSupportModules(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeUnlockService.GetChassisAndSupportModules(
                UpgradeEffectResolver.MaximumUpgradeLevel + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeUnlockService.GetWeaponModules(6, GameSpriteFaction.Remnants));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeUnlockService.GetWeaponModules(1, GameSpriteFaction.None));
    }
}
