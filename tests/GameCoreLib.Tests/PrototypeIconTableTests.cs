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

/// <summary>
/// Verifies the combined chassis and weapon icons of saved prototype designs.
/// </summary>
public sealed class PrototypeIconTableTests
{
    /// <summary>
    /// Verifies the icon of one combination per chassis size class.
    /// </summary>
    [Fact]
    public void CombinedIconsMatchTheOriginalTable()
    {
        Assert.Equal(77, PrototypeIconTable.GetIconIndex(new PrototypeConfiguration(PrototypeChassisSize.Small, 0)));
        Assert.Equal(78, PrototypeIconTable.GetIconIndex(new PrototypeConfiguration(PrototypeChassisSize.Small, 9)));
        Assert.Equal(79, PrototypeIconTable.GetIconIndex(new PrototypeConfiguration(PrototypeChassisSize.Small, 18)));
        Assert.Equal(80, PrototypeIconTable.GetIconIndex(new PrototypeConfiguration(PrototypeChassisSize.Medium, 0)));
        Assert.Equal(86, PrototypeIconTable.GetIconIndex(new PrototypeConfiguration(PrototypeChassisSize.Medium, 21)));
        Assert.Equal(87, PrototypeIconTable.GetIconIndex(new PrototypeConfiguration(PrototypeChassisSize.Large, 0)));
        Assert.Equal(97, PrototypeIconTable.GetIconIndex(new PrototypeConfiguration(PrototypeChassisSize.Large, 30)));
    }

    /// <summary>
    /// Verifies that every design a player can actually save has a combined icon.
    /// </summary>
    [Fact]
    public void EveryDesignWithinTheLoadCapacityHasAnIcon()
    {
        var icons = new List<int>();
        for (int sizeClass = 0; sizeClass < PrototypeModuleCatalog.ChassisSizeCount; sizeClass++)
        {
            for (int group = 0; group < PrototypeModuleCatalog.WeaponGroupCount; group++)
            {
                var design = new PrototypeConfiguration(
                    (PrototypeChassisSize)sizeClass,
                    PrototypeModuleCatalog.GetWeaponIndex(group, GameSpriteFaction.Remnants));
                if (!design.IsWithinLoadCapacity)
                {
                    continue;
                }

                Assert.True(PrototypeIconTable.TryGetIconIndex(design, out int iconIndex));
                icons.Add(iconIndex);
            }
        }

        Assert.Equal(19, icons.Count);
        Assert.Equal(icons.Count, icons.Distinct().Count());
    }

    /// <summary>
    /// Verifies that combinations blocked by the load capacity have no icon.
    /// </summary>
    [Fact]
    public void UnreachableCombinationsHaveNoIcon()
    {
        Assert.False(PrototypeIconTable.TryGetIconIndex(
            new PrototypeConfiguration(PrototypeChassisSize.Small, 3),
            out _));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PrototypeIconTable.GetIconIndex(new PrototypeConfiguration(PrototypeChassisSize.Medium, 24)));
    }
}
