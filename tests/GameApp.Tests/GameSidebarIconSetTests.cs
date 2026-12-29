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

/// <summary>Checks the command atlas layout independently of the graphics device.</summary>
public sealed class GameSidebarIconSetTests
{
    /// <summary>All usable module icons occupy unique cells outside the command strip.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void ModulesFitAtlas(GameSpriteFaction faction)
    {
        var modules = PrototypeUnlockService.GetChassisAndSupportModules(UpgradeEffectResolver.MaximumUpgradeLevel)
            .Concat(PrototypeUnlockService.GetWeaponModules(UpgradeEffectResolver.MaximumUpgradeLevel, faction));
        var indices = modules.Select(index => PrototypeModuleCatalog.Get(index).SidebarIconIndex)
            .Append(GameSidebarPrototypeLayout.ConfiguratorIconIndex)
            .Append(GameSidebarPrototypeLayout.SaveIconIndex)
            .Distinct().ToArray();

        Assert.Equal(indices.Length, indices.Select(GameSidebarIconSet.Cell).Distinct().Count());
        foreach (int index in indices)
        {
            Assert.InRange(index, 56, 76);
            var cell = GameSidebarIconSet.Cell(index);
            Assert.InRange(cell.Right, 128, 2048);
            Assert.InRange(cell.Bottom, 128, 1024);
        }
    }
}
