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
/// Verifies the modular-vehicle upper-assembly catalog.
/// </summary>
public sealed class PrototypeWeaponCatalogTests
{
    /// <summary>Verifies every upper sprite in module-table order.</summary>
    [Fact]
    public void CatalogContainsAllAnalyzedUpperSprites()
    {
        int[] expectedSpriteIds =
        [
            203, 53, 131,
            199, 50, 127,
            202, 52, 130,
            201, 51, 129,
            197, 48, 125,
            196, 46, 124,
            200, 45, 126,
            206, 47, 128,
            198, 49, 132,
            204, 204, 204,
            205, 205, 205,
        ];

        Assert.Equal(PrototypeModuleCatalog.FirstSupportIndex, PrototypeWeaponCatalog.All.Count);
        Assert.Equal(expectedSpriteIds, PrototypeWeaponCatalog.All.Select(item => item.SpriteId));
        Assert.Equal(Enumerable.Range(0, expectedSpriteIds.Length),
            PrototypeWeaponCatalog.All.Select(item => item.WeaponIndex));
    }

    /// <summary>Verifies that only transporter definitions expose a capacity.</summary>
    [Fact]
    public void TransportCapacityBelongsToTransportRoles()
    {
        Assert.Equal([5, 5, 5, 10, 10, 10],
            PrototypeWeaponCatalog.All.Take(6).Select(item => item.TransportCapacity));
        Assert.All(PrototypeWeaponCatalog.All.Skip(6), item =>
            Assert.Equal(0, item.TransportCapacity));
    }

    /// <summary>Verifies that the runtime resolver rejects cross-faction configurations.</summary>
    [Fact]
    public void RuntimeResolverRequiresMatchingChassisAndFaction()
    {
        var remnants = new PrototypeConfiguration(PrototypeChassisSize.Small, 12);
        var ashborn = new PrototypeConfiguration(PrototypeChassisSize.Small, 13);

        Assert.True(PrototypeRuntimeResolver.TryResolve(
            133,
            remnants.ToConfigurationWord(),
            out _,
            out PrototypeWeaponDefinition? weapon));
        Assert.Equal(197, weapon.SpriteId);
        Assert.False(PrototypeRuntimeResolver.TryResolve(
            133,
            ashborn.ToConfigurationWord(),
            out _,
            out _));
        Assert.False(PrototypeRuntimeResolver.TryResolve(
            136,
            remnants.ToConfigurationWord(),
            out _,
            out _));
    }
}
