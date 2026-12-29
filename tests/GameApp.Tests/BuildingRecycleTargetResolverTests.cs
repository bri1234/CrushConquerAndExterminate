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

using GameApp.BuildingInteraction;
using GameApp.GameScreen;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies pointer resolution for the active building-recycling mode.
/// </summary>
public sealed class BuildingRecycleTargetResolverTests
{
    /// <summary>
    /// Resolves only an owned constructing or operational building below the pointer.
    /// </summary>
    [Fact]
    public void ResolveRequiresOwnedRecyclableBuilding()
    {
        var map = new GameMap(12, 12);
        var system = new BuildingSystem(map);
        StructureEntity structure = system.StartDirectConstruction(
            Guid.NewGuid(),
            definitionId: 116,
            FixedVector2.FromPixels(
                4 * MapTile.WidthInPixels,
                4 * MapTile.HeightInPixels),
            ownerId: 1);
        Rectangle bounds = EntitySelectionHitTester.GetWorldBounds(structure);

        Assert.Same(
            structure,
            BuildingRecycleTargetResolver.Resolve(map, 1, bounds.Center));

        for (int tick = 0;
             tick < BuildingDefinitionCatalog.Get(structure.DefinitionId).ConstructionDurationTicks;
             tick++)
        {
            system.AdvanceTick();
        }

        Assert.Same(
            structure,
            BuildingRecycleTargetResolver.Resolve(map, 1, bounds.Center));
        Assert.Null(BuildingRecycleTargetResolver.Resolve(map, 2, bounds.Center));

        system.StartRecycling(structure.Id);
        Assert.Null(BuildingRecycleTargetResolver.Resolve(map, 1, bounds.Center));
    }
}
