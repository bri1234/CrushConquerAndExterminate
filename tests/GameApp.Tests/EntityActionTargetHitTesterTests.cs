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

using GameApp.GameScreen;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies pointer hit testing for entity-targeted actions.
/// </summary>
public sealed class EntityActionTargetHitTesterTests
{
    /// <summary>
    /// Finds an oil patch for actions without making it normally selectable.
    /// </summary>
    [Fact]
    public void OilPatchIsActionableButNotSelectable()
    {
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(96, 96),
            ownerId: 0,
            spriteId: 16);
        Point pointer = new(65, 65);

        GameEntity? actionTarget = EntityActionTargetHitTester.FindTopmost(
            [oilPatch],
            pointer);
        GameEntity? selectionTarget = EntitySelectionHitTester.FindTopmost(
            [oilPatch],
            pointer);

        Assert.Same(oilPatch, actionTarget);
        Assert.Null(selectionTarget);
    }

    /// <summary>
    /// Keeps ordinary entities above an oil patch occupying the same pointer location.
    /// </summary>
    [Fact]
    public void MobileEntityCoversOilPatchForActionHitTesting()
    {
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(96, 96),
            ownerId: 0,
            spriteId: 16);
        var unit = new Infantry(
            FixedVector2.FromPixels(100, 100),
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId: 6,
            spriteId: 212);

        GameEntity? target = EntityActionTargetHitTester.FindTopmost(
            [oilPatch, unit],
            new Point(100, 100));

        Assert.Same(unit, target);
    }

    /// <summary>
    /// Excludes an oil patch hidden below its occupying extractor from action hit testing.
    /// </summary>
    [Fact]
    public void OccupiedOilPatchIsNotActionable()
    {
        FixedVector2 position = FixedVector2.FromPixels(96, 96);
        var map = new GameMap(10, 10);
        var vehicle = new Vehicle(
            position,
            maximumHitPoints: 1000,
            ownerId: 1,
            definitionId: 45,
            spriteId: 236);
        var oilPatch = new OilPatch(position, ownerId: 0, spriteId: 16);
        map.AddEntity(vehicle);
        map.AddEntity(oilPatch);
        _ = new BuildingSystem(map).DeployVehicle(vehicle.Id);

        GameEntity? target = EntityActionTargetHitTester.FindTopmost(
            [oilPatch],
            new Point(100, 100));

        Assert.True(oilPatch.IsOccupied);
        Assert.Null(target);
    }
}
