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
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies unit and structure pointer selection in world space.
/// </summary>
public sealed class EntitySelectionHitTesterTests
{
    /// <summary>
    /// Answers a click on the ground a building stands on, not on its whole footprint.
    /// </summary>
    /// <remarks>
    /// The footprint of building 72 reserves five tile rows because its sprite is that tall,
    /// but the building rests on the middle two. Units walk through the rest, and so does the
    /// pointer. What is drawn around the building keeps the complete footprint.
    /// </remarks>
    [Fact]
    public void BuildingSelectionUsesTheGroundItStandsOn()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(72);
        var building = new Building(
            FixedVector2.FromPixels(320, 320),
            definition.MaximumHitPoints,
            ownerId: 0,
            definition.Id,
            definition.SpriteId);

        Assert.Equal(
            new Rectangle(256, 256, 128, 160),
            EntitySelectionHitTester.GetWorldBounds(building));
        Assert.Equal(
            new Rectangle(256, 320, 128, 64),
            EntitySelectionHitTester.GetPointerBounds(building));

        // The two rows the building stands on answer, the free rows above it do not.
        Assert.Same(
            building,
            EntitySelectionHitTester.FindTopmost([building], new Point(256, 320)));
        Assert.Same(
            building,
            EntitySelectionHitTester.FindTopmost([building], new Point(383, 383)));
        Assert.Null(EntitySelectionHitTester.FindTopmost([building], new Point(256, 256)));
        Assert.Null(EntitySelectionHitTester.FindTopmost([building], new Point(320, 319)));
        Assert.Null(EntitySelectionHitTester.FindTopmost([building], new Point(255, 320)));

        Assert.Same(building, EntitySelectionHitTester.FindUpgradeTarget([building], new Point(320, 280)));
        Assert.Null(EntitySelectionHitTester.FindUpgradeTarget([building], new Point(255, 320)));
    }

    /// <summary>
    /// Centers a one-tile hit area on a ground unit anchor.
    /// </summary>
    [Fact]
    public void GroundUnitSelectionIsCenteredOnAnchor()
    {
        var infantry = new Infantry(
            FixedVector2.FromPixels(100, 80),
            maximumHitPoints: 100,
            ownerId: 0,
            definitionId: 0,
            spriteId: 17);

        Assert.Equal(
            new Rectangle(84, 64, 32, 32),
            EntitySelectionHitTester.GetWorldBounds(infantry));
    }

    /// <summary>
    /// Uses the corrected visual anchor for a real one-tile infantry definition.
    /// </summary>
    [Fact]
    public void InfantrySelectionAndStatusBoundsUseTileCenter()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);
        var infantry = new Infantry(
            FixedVector2.FromPixels(96, 64),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);

        Rectangle expectedBounds = new(96, 64, 32, 32);
        Assert.Equal(expectedBounds, EntitySelectionHitTester.GetWorldBounds(infantry));

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            infantry,
            new Dictionary<int, PlayerProductionState>());
        Assert.Equal(expectedBounds, status.WorldBounds);
    }

    /// <summary>
    /// Selects an aircraft above a ground unit when their displayed areas overlap.
    /// </summary>
    [Fact]
    public void AircraftWinsOverlappingDrawOrder()
    {
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(100, 100),
            maximumHitPoints: 100,
            ownerId: 0,
            definitionId: 0,
            spriteId: 21);
        var aircraft = new Aircraft(
            FixedVector2.FromPixels(100, 132),
            maximumHitPoints: 100,
            ownerId: 0,
            definitionId: 0,
            spriteId: 42)
        {
            Height = Fixed64.FromInt32(32),
        };

        GameEntity? selected = EntitySelectionHitTester.FindTopmost(
            [aircraft, vehicle],
            new Point(100, 100));

        Assert.Same(aircraft, selected);
    }

    /// <summary>
    /// Ignores map resources that are neither units nor structures.
    /// </summary>
    [Fact]
    public void OilPatchIsNotSelectable()
    {
        var oilPatch = new OilPatch(FixedVector2.FromPixels(100, 100), ownerId: 0, spriteId: 16);

        Assert.Null(EntitySelectionHitTester.FindTopmost([oilPatch], new Point(100, 100)));
    }

    /// <summary>
    /// Treats a neutral technology bunker as a selectable map structure.
    /// </summary>
    [Fact]
    public void TechBunkerIsSelectable()
    {
        var bunker = new TechBunker(FixedVector2.FromPixels(100, 100), ownerId: 0, spriteId: 151);

        Assert.Equal(
            new Rectangle(96, 96, 32, 32),
            EntitySelectionHitTester.GetWorldBounds(bunker));
        Assert.Same(
            bunker,
            EntitySelectionHitTester.FindTopmost([bunker], new Point(100, 100)));
    }

    /// <summary>
    /// Finds every selectable entity intersecting a rectangle and ignores map resources.
    /// </summary>
    [Fact]
    public void RectangleSelectionFindsIntersectingSelectableEntities()
    {
        var first = new Infantry(
            FixedVector2.FromPixels(100, 80),
            maximumHitPoints: 100,
            ownerId: 0,
            definitionId: 0,
            spriteId: 17);
        var second = new Vehicle(
            FixedVector2.FromPixels(180, 80),
            maximumHitPoints: 100,
            ownerId: 0,
            definitionId: 0,
            spriteId: 21);
        var outside = new Infantry(
            FixedVector2.FromPixels(240, 80),
            maximumHitPoints: 100,
            ownerId: 0,
            definitionId: 0,
            spriteId: 17);
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(140, 80),
            ownerId: 0,
            spriteId: 16);

        IReadOnlyList<GameEntity> selected = EntitySelectionHitTester.FindIntersecting(
            [first, oilPatch, second, outside],
            new Rectangle(80, 60, 130, 41));

        Assert.Equal([first, second], selected);
    }

    /// <summary>
    /// Includes a building when the rectangle touches the ground it stands on.
    /// </summary>
    [Fact]
    public void RectangleSelectionUsesTheGroundABuildingStandsOn()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(72);
        var building = new Building(
            FixedVector2.FromPixels(320, 320),
            definition.MaximumHitPoints,
            ownerId: 0,
            definition.Id,
            definition.SpriteId);

        Assert.Equal(
            [building],
            EntitySelectionHitTester.FindIntersecting([building], new Rectangle(250, 314, 7, 7)));
        Assert.Empty(
            EntitySelectionHitTester.FindIntersecting([building], new Rectangle(250, 250, 7, 7)));
    }

    /// <summary>
    /// Exposes current and maximum hit points for the selected unit overlay.
    /// </summary>
    [Fact]
    public void UnitStatusContainsCurrentDamage()
    {
        var infantry = new Infantry(
            FixedVector2.FromPixels(100, 100),
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId: 0,
            spriteId: 17);
        infantry.ApplyDamage(35);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            infantry,
            new Dictionary<int, PlayerProductionState>());

        Assert.Equal(65, status.HitPoints);
        Assert.Equal(100, status.MaximumHitPoints);
        Assert.False(status.IsBuilding);
    }

    /// <summary>
    /// Adds optional tank content only to a faction tanker selection status.
    /// </summary>
    [Fact]
    public void TankerStatusContainsTankContent()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(48);
        var tanker = new Vehicle(
            FixedVector2.FromPixels(100, 100),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            tanker,
            new Dictionary<int, PlayerProductionState>());

        Assert.Equal(0, status.TankContent);
        Assert.Equal(400, status.MaximumTankContent);
    }

    /// <summary>
    /// Resolves the remaining content and fixed maximum for an oil-source hover overlay.
    /// </summary>
    [Fact]
    public void OilPatchStatusContainsOilContent()
    {
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(100, 100),
            ownerId: 0,
            spriteId: 16);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            oilPatch,
            new Dictionary<int, PlayerProductionState>());

        Assert.Equal(100_000, status.OilContent);
        Assert.Equal(100_000, status.MaximumOilContent);
        Assert.Null(status.TankContent);
    }

    /// <summary>
    /// Displays drillrig oil instead of building technology fields.
    /// </summary>
    [Theory]
    [InlineData(87)]
    [InlineData(88)]
    [InlineData(89)]
    public void DrillrigStatusContainsOilInsteadOfTechnology(int definitionId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var drillrig = new Building(
            FixedVector2.FromPixels(100, 100),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);
        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            drillrig,
            new Dictionary<int, PlayerProductionState>());

        Assert.True(status.IsBuilding);
        Assert.Equal(0, status.TechnologyLevel);
        Assert.Equal(OilPatch.MaximumOilContent, status.OilContent);
        Assert.Equal(OilPatch.MaximumOilContent, status.MaximumOilContent);
    }

    /// <summary>
    /// Uses actual remaining construction health as the selected building's displayed value.
    /// </summary>
    [Fact]
    public void BuildingStatusContainsCurrentConstructionDamage()
    {
        var map = new GameCoreLib.Map.GameMap(16, 16);
        Building building = AddBuilding(map, definitionId: 75, ownerId: 1, 320, 320);
        building.State = StructureState.Constructing;
        building.ApplyDamage(building.MaximumHitPoints / 2);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            building,
            new Dictionary<int, PlayerProductionState>());

        Assert.Equal(building.MaximumHitPoints / 2, status.HitPoints);
        Assert.Equal(building.MaximumHitPoints, status.MaximumHitPoints);
    }

    /// <summary>
    /// Resolves the individual upgrade level completed through the production system.
    /// </summary>
    [Fact]
    public void BuildingStatusContainsIndividualUpgradeLevel()
    {
        var map = new GameCoreLib.Map.GameMap(16, 16);
        var player = new PlayerProductionState(
            playerId: 1,
            GameSpriteFaction.Remnants,
            resources: 1000);
        Building research = AddBuilding(map, definitionId: 99, player.PlayerId, 160, 160);
        Building target = AddBuilding(map, definitionId: 75, player.PlayerId, 320, 320);
        var production = new ProductionSystem(map, [player]);
        production.StartBuildingUpgrade(Guid.NewGuid(), player.PlayerId, research.Id, target.Id);
        AdvanceUntilComplete(production);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            target,
            production.Players);

        Assert.True(status.IsBuilding);
        Assert.Equal(1, status.TechnologyLevel);
    }

    /// <summary>
    /// Resolves faction-wide weapons technology for the corresponding building family.
    /// </summary>
    [Fact]
    public void BuildingStatusContainsFactionWideTechnologyLevel()
    {
        var map = new GameCoreLib.Map.GameMap(16, 16);
        var player = new PlayerProductionState(
            playerId: 1,
            GameSpriteFaction.Remnants,
            resources: 1000);
        Building research = AddBuilding(map, definitionId: 99, player.PlayerId, 160, 160);
        Building target = AddBuilding(map, definitionId: 81, player.PlayerId, 320, 320);
        var production = new ProductionSystem(map, [player]);
        production.StartBuildingUpgrade(Guid.NewGuid(), player.PlayerId, research.Id, target.Id);
        AdvanceUntilComplete(production);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            target,
            production.Players);

        Assert.Equal(1, target.UpgradeLevel);
        Assert.Equal(1, status.TechnologyLevel);
    }

    /// <summary>
    /// Creates one operational regular building for a status-resolution test.
    /// </summary>
    /// <param name="map">The map receiving the building.</param>
    /// <param name="definitionId">The building definition identifier.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="x">The horizontal world position.</param>
    /// <param name="y">The vertical world position.</param>
    /// <returns>The created building.</returns>
    private static Building AddBuilding(
        GameCoreLib.Map.GameMap map,
        int definitionId,
        int ownerId,
        int x,
        int y)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            FixedVector2.FromPixels(x, y),
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
        map.AddEntity(building);
        return building;
    }

    /// <summary>
    /// Advances a single upgrade order through completion.
    /// </summary>
    /// <param name="production">The production system containing the order.</param>
    private static void AdvanceUntilComplete(ProductionSystem production)
    {
        for (int tick = 0; production.Orders.Count > 0 && tick < 600; tick++)
        {
            production.AdvanceTick();
        }

        Assert.Empty(production.Orders);
    }
}
