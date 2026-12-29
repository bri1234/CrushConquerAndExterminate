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
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the muzzles a modular vehicle fires from.
/// </summary>
public sealed class PrototypeMuzzleTests
{
    /// <summary>The number of directions one compiled muzzle row covers.</summary>
    private const int DirectionCount = 16;

    /// <summary>
    /// Verifies that every offensive assembly has a muzzle in every direction.
    /// </summary>
    [Fact]
    public void EveryOffensiveAssemblyHasMuzzlesInAllDirections()
    {
        int covered = 0;
        foreach (PrototypeWeaponDefinition weapon in PrototypeWeaponCatalog.All
            .Where(candidate => candidate.Role == PrototypeWeaponRole.Weapon))
        {
            int definitionId = GetChassisDefinitionId(weapon.WeaponIndex);
            for (int direction = 0; direction < DirectionCount; direction++)
            {
                Assert.NotEmpty(MuzzleCatalog.GetPrototypeMuzzles(
                    definitionId,
                    weapon.WeaponIndex,
                    (byte)(direction * (256 / DirectionCount)),
                    groupIndex: 0));
            }

            covered++;
        }

        Assert.Equal(18, covered);
    }

    /// <summary>
    /// Verifies that an assembly without a weapon contributes no muzzle.
    /// </summary>
    [Fact]
    public void SupportAssemblyHasNoMuzzles()
    {
        foreach (PrototypeWeaponDefinition weapon in PrototypeWeaponCatalog.All
            .Where(candidate => candidate.Role != PrototypeWeaponRole.Weapon))
        {
            Assert.Empty(MuzzleCatalog.GetPrototypeMuzzles(
                GetChassisDefinitionId(weapon.WeaponIndex),
                weapon.WeaponIndex,
                aimAngle: 0,
                groupIndex: 0));
        }
    }

    /// <summary>
    /// Verifies that the same assembly sits at different heights on different chassis.
    /// </summary>
    /// <remarks>
    /// The muzzles belong to the assembly and are stored once; what separates two chassis of
    /// the same faction is the constant offset they draw the assembly at.
    /// </remarks>
    [Fact]
    public void ChassisMountOffsetSeparatesTheSameAssembly()
    {
        const int thunderstrikeRemnants = 27;
        MuzzleOffset small = Single(133, thunderstrikeRemnants);
        MuzzleOffset medium = Single(136, thunderstrikeRemnants);
        MuzzleOffset large = Single(139, thunderstrikeRemnants);

        // The three Remnants chassis draw their assembly at (0, -10), (-2, -14) and (0, -11).
        Assert.Equal(small.XInPixels - 2, medium.XInPixels);
        Assert.Equal(small.YInPixels - 4, medium.YInPixels);
        Assert.Equal(small.XInPixels, large.XInPixels);
        Assert.Equal(small.YInPixels - 1, large.YInPixels);
    }

    /// <summary>
    /// Verifies that a chassis rejects an assembly of another faction.
    /// </summary>
    [Fact]
    public void ChassisHasNoMuzzlesForAnotherFactionAssembly()
    {
        Assert.Empty(MuzzleCatalog.GetPrototypeMuzzles(133, 13, aimAngle: 0, groupIndex: 0));
        Assert.NotEmpty(MuzzleCatalog.GetPrototypeMuzzles(134, 13, aimAngle: 0, groupIndex: 0));
    }

    /// <summary>
    /// Verifies that an armed assembly reports a firing duration of its own.
    /// </summary>
    [Fact]
    public void ArmedAssemblyReportsItsFiringDuration()
    {
        Assert.True(MuzzleCatalog.GetPrototypeFiringDurationTicks(133, 12) > 0);
        Assert.Equal(
            MuzzleCatalog.GetPrototypeFiringDurationTicks(133, 12),
            MuzzleCatalog.GetPrototypeFiringDurationTicks(139, 12));
    }

    /// <summary>Gets the chassis one assembly fits on, for the small size.</summary>
    /// <param name="weaponIndex">The module-table index of the assembly.</param>
    /// <returns>The entity-definition identifier of the matching small chassis.</returns>
    private static int GetChassisDefinitionId(int weaponIndex) =>
        PrototypeChassisResolver.AllDefinitionIds.Single(definitionId =>
            PrototypeChassisResolver.GetChassisSize(definitionId) == PrototypeChassisSize.Small &&
            PrototypeChassisResolver.GetFactionColumn(definitionId) ==
                weaponIndex % PrototypeModuleCatalog.FactionVariantCount);

    /// <summary>Gets the single muzzle one assembly fires north from.</summary>
    /// <param name="definitionId">The chassis entity-definition identifier.</param>
    /// <param name="weaponIndex">The module-table index of the assembly.</param>
    /// <returns>The only muzzle of the first group.</returns>
    private static MuzzleOffset Single(int definitionId, int weaponIndex) =>
        Assert.Single(MuzzleCatalog.GetPrototypeMuzzles(
            definitionId,
            weaponIndex,
            aimAngle: 0,
            groupIndex: 0));
}
