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
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies pointer targeting for mobile-headquarters transformation.
/// </summary>
public sealed class HeadquartersDeploymentTargetResolverTests
{
    /// <summary>
    /// Resolves an owned mobile headquarters only while its building footprint is valid.
    /// </summary>
    [Fact]
    public void ResolveRequiresOwnedVehicleAndValidFootprint()
    {
        var map = new GameMap(16, 16);
        Vehicle vehicle = AddMobileHeadquarters(map, ownerId: 1);
        var pointer = new Point(
            (int)vehicle.Position.X.ToSingle(),
            (int)vehicle.Position.Y.ToSingle());

        Assert.Null(HeadquartersDeploymentTargetResolver.Resolve(map, 1, pointer, new HashSet<Guid>()));

        HashSet<Guid> selection = [vehicle.Id];
        Assert.Same(vehicle, HeadquartersDeploymentTargetResolver.Resolve(map, 1, pointer, selection));
        Assert.Null(HeadquartersDeploymentTargetResolver.Resolve(map, 2, pointer, selection));

        UnitDefinition infantryDefinition = UnitDefinitionCatalog.Get(6);
        var infantry = new Infantry(
            vehicle.Position,
            infantryDefinition.MaximumHitPoints,
            ownerId: 1,
            infantryDefinition.DefinitionId,
            infantryDefinition.SpriteId);
        map.AddEntity(infantry);
        Assert.Null(HeadquartersDeploymentTargetResolver.Resolve(map, 1, pointer, selection));
        map.RemoveEntity(infantry);

        for (int column = 0; column < map.WidthInTiles; column++)
        {
            for (int row = 0; row < map.HeightInTiles; row++)
            {
                map.Tiles[column, row].Terrain = TerrainAttribute.NoBuild;
            }
        }

        Assert.Null(HeadquartersDeploymentTargetResolver.Resolve(map, 1, pointer, selection));
    }

    /// <summary>
    /// Adds one Remnants mobile headquarters at a map position with sufficient surrounding space.
    /// </summary>
    /// <param name="map">The target map.</param>
    /// <param name="ownerId">The vehicle owner.</param>
    /// <returns>The added vehicle.</returns>
    private static Vehicle AddMobileHeadquarters(GameMap map, int ownerId)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(42);
        var vehicle = new Vehicle(
            GameCoreLib.Numerics.FixedVector2.FromPixels(
                6 * MapTile.WidthInPixels,
                6 * MapTile.HeightInPixels),
            definition.MaximumHitPoints,
            ownerId,
            definition.DefinitionId,
            definition.SpriteId);
        map.AddEntity(vehicle);
        return vehicle;
    }
}
