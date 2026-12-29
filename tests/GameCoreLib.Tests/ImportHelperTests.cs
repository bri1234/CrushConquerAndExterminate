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
using GameCoreLib.Helper;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies conversion of CPLC object identifiers into runtime entities.</summary>
public sealed class ImportHelperTests
{
    /// <summary>
    /// Resolves a regular building from the definition of its sprite.
    /// </summary>
    [Fact]
    public void ImportedBuildingUsesSpriteDefinition()
    {
        Assert.True(KkndEntityImporter.TryCreateStructure(
            spriteId: 189,
            team: 2,
            FixedVector2.FromPixels(3172, 132),
            out StructureEntity? structure));

        Building building = Assert.IsType<Building>(structure);
        Assert.Equal(84, building.DefinitionId);
        Assert.Equal(189, building.SpriteId);
        Assert.Equal(6000, building.MaximumHitPoints);
        Assert.Equal(2, building.OwnerId);
    }

    /// <summary>
    /// Leaves out a hut, whose sprite has no building definition the simulation could run.
    /// </summary>
    [Fact]
    public void StructureWithoutBuildingDefinitionIsNotImported()
    {
        Assert.False(KkndEntityImporter.TryCreateStructure(
            spriteId: 13,
            team: 0,
            FixedVector2.FromPixels(2470, 2584),
            out StructureEntity? structure));
        Assert.Null(structure);
    }
}
