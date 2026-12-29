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
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic construction and reuse of group flow fields.
/// </summary>
public sealed class FlowFieldTests
{
    /// <summary>
    /// Builds octile integration costs and follows them into the shared target area.
    /// </summary>
    [Fact]
    public void OpenFieldUsesOctileCostsTowardGoal()
    {
        var map = new GameMap(12, 12);
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);
        FlowField field = FlowFieldBuilder.Build(
            new UnitNavigationMap(map),
            definition,
            new Rectangle(8, 8, 1, 1));

        Assert.Equal(98, field.GetIntegrationCost(new Point(1, 1)));
        Assert.True(field.TryCreateLookAhead(new Point(1, 1), 20, out var path));
        Assert.Equal(7, path.Count);
        Assert.Equal(new Point(8, 8), UnitNavigationGrid.GetCell(path[^1]));
    }

    /// <summary>
    /// Routes field directions around the complete footprint of a static building.
    /// </summary>
    [Fact]
    public void FieldAvoidsBuildingFootprint()
    {
        var map = new GameMap(14, 12);
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(75);
        var building = new Building(
            CellPosition(6, 5),
            buildingDefinition.MaximumHitPoints,
            ownerId: 1,
            buildingDefinition.Id,
            buildingDefinition.SpriteId);
        building.RestorePersistentState(CreateEntityId(75));
        map.AddEntity(building);
        Rectangle footprint = buildingDefinition.Footprint.GetTileBounds(6, 5);

        FlowField field = FlowFieldBuilder.Build(
            new UnitNavigationMap(map),
            UnitDefinitionCatalog.Get(6),
            new Rectangle(11, 5, 1, 1));

        Assert.True(field.TryCreateLookAhead(new Point(2, 5), 30, out var path));
        Assert.DoesNotContain(path, waypoint =>
            footprint.Contains(UnitNavigationGrid.GetCell(waypoint)));
        Assert.Equal(new Point(11, 5), UnitNavigationGrid.GetCell(path[^1]));
    }

    /// <summary>
    /// Gives eight compatible members one shared field while retaining short route windows.
    /// </summary>
    [Fact]
    public void EligibleMovementGroupBuildsOneSharedField()
    {
        var map = new GameMap(50, 20);
        const uint movementGroupId = 17;
        var units = new List<MobileEntity>();
        var destinations = new List<FixedVector2>();
        for (int index = 0; index < FlowFieldGroupCatalog.MinimumUnitCount; index++)
        {
            MobileEntity unit = CreateInfantry(2, index + 2, index + 1);
            FixedVector2 destination = UnitSubCell.GetWorldPosition(
                new Point(42, index + 2),
                slot: 0);
            unit.AssignGroupDestination(destination, movementGroupId);
            map.AddEntity(unit);
            units.Add(unit);
            destinations.Add(destination);
        }

        var repository = new FlowFieldRepository();
        var movement = new UnitMovementSystem(map, repository);
        movement.AdvanceTick();

        Assert.Equal(1, repository.Count);
        for (int index = 0; index < units.Count; index++)
        {
            MobileEntity unit = units[index];
            Assert.Equal(movementGroupId, unit.MovementGroupId);
            Assert.Equal(destinations[index], unit.Destination);
            Assert.NotEmpty(unit.NavigationPath);
            Assert.True(unit.NavigationPath.Count <= 12);
        }

        for (int tick = 1;
             tick < 2000 && units.Where((unit, index) => unit.Position != destinations[index]).Any();
             tick++)
        {
            movement.AdvanceTick();
        }

        for (int index = 0; index < units.Count; index++)
        {
            Assert.Equal(destinations[index], units[index].Position);
        }
    }

    /// <summary>
    /// Creates one stable infantry unit at an exact navigation cell.
    /// </summary>
    /// <param name="column">The horizontal cell.</param>
    /// <param name="row">The vertical cell.</param>
    /// <param name="entityIndex">The stable entity identifier suffix.</param>
    /// <returns>The created infantry unit.</returns>
    private static MobileEntity CreateInfantry(int column, int row, int entityIndex) =>
        UnitFactory.Create(
            UnitDefinitionCatalog.Get(6),
            CellPosition(column, row),
            ownerId: 1,
            CreateEntityId(entityIndex),
            armorUpgradeLevel: 0);

    /// <summary>
    /// Converts one navigation cell to an exact world position.
    /// </summary>
    /// <param name="column">The horizontal cell.</param>
    /// <param name="row">The vertical cell.</param>
    /// <returns>The corresponding world position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a stable non-empty test entity identifier.
    /// </summary>
    /// <param name="index">The numeric identifier suffix.</param>
    /// <returns>The stable identifier.</returns>
    private static Guid CreateEntityId(int index) =>
        new($"00000000-0000-0000-0000-{index:000000000000}");
}
