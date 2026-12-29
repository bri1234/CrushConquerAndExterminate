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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the per-player count limits for regular buildings.
/// </summary>
public sealed class BuildingCountLimitPolicyTests
{
    /// <summary>
    /// Verifies unlimited, unique, and regular definition groups.
    /// </summary>
    [Theory]
    [InlineData(87, null)]
    [InlineData(89, null)]
    [InlineData(115, null)]
    [InlineData(120, null)]
    [InlineData(81, 1)]
    [InlineData(83, 1)]
    [InlineData(99, 1)]
    [InlineData(101, 1)]
    [InlineData(72, 4)]
    [InlineData(75, 4)]
    [InlineData(103, 4)]
    [InlineData(114, 4)]
    public void DefinitionsUseExpectedMaximumCount(int definitionId, int? expectedMaximum)
    {
        Assert.Equal(expectedMaximum, BuildingCountLimitPolicy.GetMaximumCount(definitionId));
    }

    /// <summary>
    /// Counts every lifecycle state except recycling and isolates counts by owner and definition.
    /// </summary>
    [Fact]
    public void CountExcludesRecyclingAndOtherOwnersOrDefinitions()
    {
        var map = new GameMap(8, 8);
        AddStructure(map, 75, ownerId: 1, StructureState.Transforming);
        AddStructure(map, 75, ownerId: 1, StructureState.Constructing);
        AddStructure(map, 75, ownerId: 1, StructureState.Operational);
        AddStructure(map, 75, ownerId: 1, StructureState.Destroying);
        AddStructure(map, 75, ownerId: 1, StructureState.Recycling);
        AddStructure(map, 75, ownerId: 2, StructureState.Operational);
        AddStructure(map, 78, ownerId: 1, StructureState.Operational);

        Assert.Equal(4, BuildingCountLimitPolicy.GetCurrentCount(map, 1, 75));
        Assert.False(BuildingCountLimitPolicy.CanCreate(map, 1, 75));
        Assert.True(BuildingCountLimitPolicy.CanCreate(map, 2, 75));
        Assert.True(BuildingCountLimitPolicy.CanCreate(map, 1, 78));
    }

    /// <summary>
    /// Verifies that unlimited definitions remain creatable at arbitrary existing counts.
    /// </summary>
    [Fact]
    public void DrillRigsAndFencesAreUnlimited()
    {
        var map = new GameMap(8, 8);
        for (int index = 0; index < 10; index++)
        {
            AddStructure(map, 87, ownerId: 1, StructureState.Operational);
            AddStructure(map, 115, ownerId: 1, StructureState.Operational);
            AddStructure(map, 118, ownerId: 1, StructureState.Operational);
        }

        Assert.True(BuildingCountLimitPolicy.CanCreate(map, 1, 87));
        Assert.True(BuildingCountLimitPolicy.CanCreate(map, 1, 115));
        Assert.True(BuildingCountLimitPolicy.CanCreate(map, 1, 118));
    }

    /// <summary>Only one weapons building of any faction definition may belong to a player.</summary>
    [Fact]
    public void WeaponsBuildingLimitSpansDefinitions()
    {
        var map = new GameMap(8, 8);
        AddStructure(map, 81, ownerId: 1, StructureState.Operational);

        Assert.False(BuildingCountLimitPolicy.CanCreate(map, ownerId: 1, definitionId: 82));
        Assert.True(BuildingCountLimitPolicy.CanCreate(map, ownerId: 2, definitionId: 82));
    }

    /// <summary>
    /// Adds one structure in a selected lifecycle state.
    /// </summary>
    private static void AddStructure(
        GameMap map,
        int definitionId,
        int ownerId,
        StructureState state)
    {
        StructureEntity structure = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            FixedVector2.Zero,
            ownerId);
        structure.State = state;
        map.AddEntity(structure);
    }
}
