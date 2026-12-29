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

using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.Render;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies which entities the shield dome is drawn around.
/// </summary>
public sealed class ShieldDomeRendererTests
{
    /// <summary>
    /// Verifies that exactly the three shield assemblies project a dome.
    /// </summary>
    [Fact]
    public void OnlyTheShieldAssemblyProjectsADome()
    {
        foreach (PrototypeWeaponDefinition weapon in PrototypeWeaponCatalog.All)
        {
            MobileEntity carrier = CreatePrototype(weapon.WeaponIndex);

            Assert.Equal(
                weapon.Role == PrototypeWeaponRole.Shield,
                ShieldDomeRenderer.IsShieldCarrier(carrier));
        }
    }

    /// <summary>
    /// Verifies that a destroyed carrier and a regular unit project nothing.
    /// </summary>
    [Fact]
    public void DestroyedCarrierAndRegularUnitProjectNothing()
    {
        const int shieldWeaponIndex = 26;
        MobileEntity carrier = CreatePrototype(shieldWeaponIndex);
        Assert.True(ShieldDomeRenderer.IsShieldCarrier(carrier));

        carrier.ApplyDamage(carrier.HitPoints);
        Assert.False(ShieldDomeRenderer.IsShieldCarrier(carrier));

        MobileEntity hoverBuggy = UnitFactory.Create(
            UnitDefinitionCatalog.Get(52),
            FixedVector2.Zero,
            ownerId: 1,
            new Guid("00000000-0000-0000-0000-000000000002"),
            armorUpgradeLevel: 0);
        Assert.False(ShieldDomeRenderer.IsShieldCarrier(hoverBuggy));
    }

    /// <summary>Creates one modular vehicle carrying the given upper assembly.</summary>
    /// <param name="weaponIndex">The module-table index of the upper assembly.</param>
    /// <returns>The created vehicle.</returns>
    private static MobileEntity CreatePrototype(int weaponIndex)
    {
        int definitionId = PrototypeChassisResolver.AllDefinitionIds.Single(candidate =>
            PrototypeChassisResolver.GetChassisSize(candidate) == PrototypeChassisSize.Small &&
            PrototypeChassisResolver.GetFactionColumn(candidate) ==
                weaponIndex % PrototypeModuleCatalog.FactionVariantCount);
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex);
        return UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            FixedVector2.Zero,
            ownerId: 1,
            new Guid("00000000-0000-0000-0000-000000000001"),
            armorUpgradeLevel: 0,
            configuration.ToConfigurationWord());
    }
}
