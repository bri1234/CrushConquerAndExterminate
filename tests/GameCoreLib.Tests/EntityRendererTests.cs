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
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic gameplay-entity rendering order.
/// </summary>
public sealed class EntityRendererTests
{
    /// <summary>
    /// Centers a one-tile infantry sprite within its navigation tile.
    /// </summary>
    [Fact]
    public void OneTileInfantryVisualAnchorUsesTileCenter()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);
        var infantry = new Infantry(
            FixedVector2.FromPixels(96, 64),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);

        Assert.Equal(new Vector2(112, 80), EntityRenderer.GetVisualAnchor(infantry));
    }

    /// <summary>
    /// Keeps an even-sized vehicle anchor centered on its existing grid intersection.
    /// </summary>
    [Fact]
    public void TwoTileVehicleVisualAnchorRemainsUnchanged()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(55);
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(96, 64),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);

        Assert.Equal(new Vector2(96, 64), EntityRenderer.GetVisualAnchor(vehicle));
    }

    /// <summary>
    /// Runs vehicle-to-building transformations at their native animation speed.
    /// </summary>
    [Fact]
    public void TransformationUsesNativeSpeedAnimationClock()
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188)
        {
            State = StructureState.Transforming,
        };
        building.AdvanceStateTick();

        TimeSpan? elapsedTime = LegacyFrameSelection.GetBuildingLayerElapsedTime(
            building,
            TimeSpan.FromSeconds(10));

        Assert.Equal(
            TimeSpan.FromSeconds(1.0 / GameRules.TicksPerSecond),
            elapsedTime);
    }

    /// <summary>
    /// Leaves the presentation clock unchanged for every other building animation.
    /// </summary>
    [Fact]
    public void OtherBuildingAnimationsKeepPresentationClock()
    {
        var building = new Building(FixedVector2.Zero, 300, 1, 72, 188);
        TimeSpan presentationElapsedTime = TimeSpan.FromSeconds(10);

        TimeSpan? elapsedTime = LegacyFrameSelection.GetBuildingLayerElapsedTime(
            building,
            presentationElapsedTime);

        Assert.Equal(presentationElapsedTime, elapsedTime);
    }

    /// <summary>
    /// Raises a cruising aircraft by half its height and leaves its shadow on the ground.
    /// </summary>
    [Fact]
    public void AircraftVisualAnchorIsRaisedAboveItsGroundAnchor()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(124);
        var aircraft = new Aircraft(
            FixedVector2.FromPixels(96, 64),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        Vector2 groundAnchor = MobileEntityVisualAnchorResolver
            .ResolveGroundAnchor(aircraft)
            .ToVector2();

        Assert.Equal(groundAnchor, EntityRenderer.GetVisualAnchor(aircraft));

        aircraft.RestoreFlightState(
            AircraftFlightState.Flying,
            AircraftFlightRules.CruiseHeight,
            flightStateElapsedTicks: 0);

        Assert.Equal(
            new Vector2(groundAnchor.X, groundAnchor.Y - (AircraftFlightRules.CruiseHeightInPixels / 2)),
            EntityRenderer.GetVisualAnchor(aircraft));
        Assert.Equal(
            groundAnchor,
            MobileEntityVisualAnchorResolver.ResolveGroundAnchor(aircraft).ToVector2());
    }

    /// <summary>
    /// Plays the one-shot takeoff sequence from the deterministic flight-state clock.
    /// </summary>
    [Fact]
    public void TakeoffAnimationUsesTheFlightStateClock()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(124);
        var aircraft = new Aircraft(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        var presentationTime = TimeSpan.FromSeconds(37);

        Assert.Equal(
            presentationTime,
            LegacyFrameSelection.GetMobileLayerElapsedTime(aircraft, presentationTime));

        aircraft.RestoreFlightState(
            AircraftFlightState.TakingOff,
            Fixed64.FromInt32(12),
            flightStateElapsedTicks: GameRules.TicksPerSecond);

        Assert.Equal(
            TimeSpan.FromSeconds(1),
            LegacyFrameSelection.GetMobileLayerElapsedTime(aircraft, presentationTime));
    }

    /// <summary>
    /// Plays the idle pose from the deterministic pose clock, not from the shared one.
    /// </summary>
    [Fact]
    public void IdlePoseAnimationUsesThePoseClock()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);
        var unit = new Infantry(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        var presentationTime = TimeSpan.FromSeconds(37);

        Assert.Equal(
            presentationTime,
            LegacyFrameSelection.GetMobileLayerElapsedTime(unit, presentationTime));

        unit.RestoreIdleBehavior(
            nextIdleActionTick: 0,
            UnitIdlePoseKind.Pose,
            poseElapsedTicks: GameRules.TicksPerSecond);

        Assert.Equal(
            TimeSpan.FromSeconds(1),
            LegacyFrameSelection.GetMobileLayerElapsedTime(unit, presentationTime));

        // The held attack image is a frozen bank, not a sequence with a clock of its own.
        unit.RestoreIdleBehavior(
            nextIdleActionTick: 0,
            UnitIdlePoseKind.AttackPose,
            poseElapsedTicks: GameRules.TicksPerSecond);

        Assert.Equal(
            presentationTime,
            LegacyFrameSelection.GetMobileLayerElapsedTime(unit, presentationTime));
    }

    /// <summary>
    /// Draws an aircraft above both map layers only after it has left the ground.
    /// </summary>
    /// <remarks>
    /// The map is drawn in two layers with the entities in between, so a unit can walk behind
    /// a treetop. An aircraft in flight is above the landscape and must not be covered by it.
    /// </remarks>
    [Fact]
    public void OnlyAircraftInTheAirAreDrawnOverTheTopmostMapLayer()
    {
        var aircraft = new Aircraft(
            FixedVector2.Zero,
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId: 124,
            spriteId: 241);
        var infantry = new Infantry(
            FixedVector2.Zero,
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId: 6,
            spriteId: 212);

        Assert.False(EntityRenderer.IsDrawnAboveMap(aircraft));
        Assert.False(EntityRenderer.IsDrawnAboveMap(infantry));

        aircraft.RestoreFlightState(AircraftFlightState.TakingOff, Fixed64.Zero, 0);

        Assert.False(EntityRenderer.IsDrawnAboveMap(aircraft));

        aircraft.RestoreFlightState(AircraftFlightState.TakingOff, Fixed64.FromInt32(1), 0);

        Assert.True(EntityRenderer.IsDrawnAboveMap(aircraft));

        aircraft.RestoreFlightState(AircraftFlightState.Flying, Fixed64.FromInt32(256), 0);

        Assert.True(EntityRenderer.IsDrawnAboveMap(aircraft));

        aircraft.RestoreFlightState(AircraftFlightState.Parked, Fixed64.Zero, 0);

        Assert.False(EntityRenderer.IsDrawnAboveMap(aircraft));
    }

    /// <summary>
    /// Draws a falling wreck over both map layers until it has hit the ground.
    /// </summary>
    [Fact]
    public void FallingWreckLeavesTheTopmostMapLayerWhenItLands()
    {
        var falling = CreateWreck(heightInPixels: 128);
        var landed = CreateWreck(heightInPixels: 0);

        Assert.True(EntityRenderer.IsDrawnAboveMap(falling));
        Assert.False(EntityRenderer.IsDrawnAboveMap(landed));
    }

    /// <summary>
    /// Keeps flat oil sources below depth-sorted ground sprites.
    /// </summary>
    [Fact]
    public void OilPatchIsRenderedBelowUnitsAndAircraft()
    {
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(100, 1000),
            ownerId: 0,
            spriteId: 16);
        var lowerInfantry = new Infantry(
            FixedVector2.FromPixels(100, 200),
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId: 6,
            spriteId: 212);
        var upperVehicle = new Vehicle(
            FixedVector2.FromPixels(100, 100),
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId: 54,
            spriteId: 238);
        var aircraft = new Aircraft(
            FixedVector2.Zero,
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId: 124,
            spriteId: 241);

        IReadOnlyList<GameEntity> ordered = EntityRenderer.OrderEntities(
            [lowerInfantry, aircraft, oilPatch, upperVehicle]);

        Assert.Equal(
            [oilPatch, aircraft, upperVehicle, lowerInfantry],
            ordered);
    }

    /// <summary>Creates a falling aircraft wreck at one height.</summary>
    /// <param name="heightInPixels">The non-negative height above the map.</param>
    /// <returns>The created wreck.</returns>
    private static FallingAircraftWreckEntity CreateWreck(int heightInPixels) =>
        new(
            FixedVector2.Zero,
            ownerId: 1,
            spriteId: 241,
            sourceEntityId: Guid.NewGuid(),
            definitionId: 124,
            bodyAngle: 0,
            heightInPixels);

    /// <summary>
    /// Draws a ground mark below every other entity, whatever their depth is.
    /// </summary>
    [Fact]
    public void GroundDecalIsRenderedBelowEveryOtherEntity()
    {
        var decal = new GroundDecalEntity(
            FixedVector2.FromPixels(100, 1000),
            ownerId: 1,
            BuildingDefinitionCatalog.ShadowSpriteId,
            animationIndex: 0);
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(100, 100),
            ownerId: 0,
            spriteId: 16);
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(
            FixedVector2.FromPixels(100, 50),
            buildingDefinition.MaximumHitPoints,
            ownerId: 1,
            buildingDefinition.Id,
            buildingDefinition.SpriteId);

        IReadOnlyList<GameEntity> ordered = EntityRenderer.OrderEntities(
            [building, oilPatch, decal]);

        Assert.Equal([decal, oilPatch, building], ordered);
    }

    /// <summary>
    /// Orders structures and mobile units by their ground positions.
    /// </summary>
    [Fact]
    public void StructuresAndMobileUnitsShareDepthOrder()
    {
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(
            FixedVector2.FromPixels(100, 1000),
            buildingDefinition.MaximumHitPoints,
            ownerId: 1,
            buildingDefinition.Id,
            buildingDefinition.SpriteId);
        var infantry = new Infantry(
            FixedVector2.FromPixels(100, 100),
            maximumHitPoints: 100,
            ownerId: 1,
            definitionId: 6,
            spriteId: 212);

        IReadOnlyList<GameEntity> ordered = EntityRenderer.OrderEntities([infantry, building]);

        Assert.Equal([infantry, building], ordered);
    }

    /// <summary>
    /// Uses a docking tanker's actual ground position instead of its target building's position.
    /// </summary>
    [Fact]
    public void DockingTankerUsesItsOwnDepth()
    {
        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(
            FixedVector2.FromPixels(100, 100),
            buildingDefinition.MaximumHitPoints,
            ownerId: 1,
            buildingDefinition.Id,
            buildingDefinition.SpriteId);
        UnitDefinition tankerDefinition = UnitDefinitionCatalog.Get(48);
        var tanker = new Vehicle(
            FixedVector2.FromPixels(100, 50),
            tankerDefinition.MaximumHitPoints,
            ownerId: 1,
            tankerDefinition.DefinitionId,
            tankerDefinition.SpriteId);
        tanker.AssignTankerRoute(
            TankerState.BackingIntoOilExtractor,
            building.Id,
            tanker.Position);

        IReadOnlyList<GameEntity> ordered = EntityRenderer.OrderEntities([building, tanker]);

        Assert.Equal([tanker, building], ordered);
    }

    /// <summary>Draws a rear vehicle before a building and a front vehicle after it.</summary>
    [Fact]
    public void BuildingOccludesOnlyTheVehicleBehindIt()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(FixedVector2.FromPixels(100, 500),
            definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        var rear = new Vehicle(FixedVector2.FromPixels(100, 400), 100, 1, 54, 238);
        var front = new Vehicle(FixedVector2.FromPixels(100, 600), 100, 1, 54, 238);

        IReadOnlyList<GroundRenderItem> items = EntityRenderer.PrepareGroundItems(
            [front, building, rear], []);
        int rearIndex = Array.FindIndex(items.ToArray(), item => item.Owner == rear);
        int baseIndex = Array.FindIndex(items.ToArray(), item => item.Owner == building);
        int frontIndex = Array.FindIndex(items.ToArray(), item => item.Owner == front);

        Assert.True(rearIndex < baseIndex);
        Assert.True(baseIndex < frontIndex);
    }

    /// <summary>Sorts a one-tile unit at its visual ground center.</summary>
    [Fact]
    public void OneTileUnitUsesCenteredGroundDepth()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(FixedVector2.FromPixels(100, 500),
            definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        var infantry = new Infantry(FixedVector2.FromPixels(100, 490), 100, 1, 6, 212);

        IReadOnlyList<GroundRenderItem> items = EntityRenderer.PrepareGroundItems(
            [infantry, building], []);
        GroundRenderItem unitItem = Assert.Single(items,
            item => item.Owner == infantry);
        GroundRenderItem buildingBase = Assert.Single(items,
            item => item.Owner == building);

        Assert.Equal(506, unitItem.Depth);
        Assert.True(buildingBase.Depth < unitItem.Depth);
    }

    /// <summary>Queues one complete building including its animated parts.</summary>
    [Fact]
    public void BuildingUsesOneModel()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(FixedVector2.FromPixels(100, 500),
            definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);

        IReadOnlyList<GroundRenderItem> items = EntityRenderer.PrepareGroundItems([building], []);
        Assert.Same(building, Assert.Single(items).Owner);
    }

    /// <summary>Sorts a placement preview between vehicles by its intended world position.</summary>
    [Fact]
    public void PlacementPreviewSharesGroundDepthOrder()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(87);
        var preview = new Building(FixedVector2.FromPixels(100, 500),
            definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        var rear = new Vehicle(FixedVector2.FromPixels(100, 400), 100, 1, 54, 238);
        var front = new Vehicle(FixedVector2.FromPixels(100, 600), 100, 1, 54, 238);

        IReadOnlyList<GroundRenderItem> items = EntityRenderer.PrepareGroundItems(
            [rear, front], [], preview);
        GroundRenderItem[] ordered = items.Where(item =>
            item.Owner == rear || item.Owner == front ||
            item.IsPreview).ToArray();

        Assert.Equal(new GameEntity[] { rear, preview, front },
            ordered.Select(item => item.Owner));
    }

    /// <summary>Keeps hull and rotating weapon in a single model submission.</summary>
    [Fact]
    public void VehicleMountSharesChassisDepth()
    {
        var vehicle = new Vehicle(FixedVector2.FromPixels(100, 500), 100, 1, 54, 238)
        {
            SecondarySprite = new SecondarySpriteState(239),
        };

        IReadOnlyList<GroundRenderItem> items = EntityRenderer.PrepareGroundItems([vehicle], []);
        Assert.Same(vehicle, Assert.Single(items).Owner);
    }

    /// <summary>Aircraft shadows are drawn by the model pass before ground entities.</summary>
    [Fact]
    public void AirborneAircraftUsesNoGroundSprite()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(FixedVector2.FromPixels(100, 500),
            definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        var aircraft = new Aircraft(FixedVector2.FromPixels(100, 400), 100, 1, 124, 241);
        aircraft.RestoreFlightState(AircraftFlightState.Flying, Fixed64.FromInt32(256), 0);

        IReadOnlyList<GroundRenderItem> items = EntityRenderer.PrepareGroundItems(
            [building, aircraft], []);
        Assert.Same(building, Assert.Single(items).Owner);
    }

    /// <summary>Sorts damage effects by their own world position and height.</summary>
    [Fact]
    public void DamageEffectHasItsOwnDepth()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(87);
        var building = new Building(FixedVector2.FromPixels(100, 500),
            definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        var effect = new EntityEffectSprite(building, 21, 9,
            new Vector2(100, 504), heightInPixels: 10, frameIndex: 0);

        IReadOnlyList<GroundRenderItem> items = EntityRenderer.PrepareGroundItems(
            [building], [effect]);
        GroundRenderItem effectItem = Assert.Single(items,
            item => item.Kind == GroundRenderItemKind.Effect);

        Assert.Equal(514, effectItem.Depth);
    }

    /// <summary>
    /// Offsets an attached vehicle sprite horizontally and vertically but never by its depth.
    /// </summary>
    [Fact]
    public void SecondaryAnchorAppliesTheAttachmentPointWithoutItsDepth()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(69);
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(96, 64),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        GameSpriteFrame frame = CreateFrameWithAttachmentPoint(new GameSpriteAttachmentPoint(0, -4, -12, 7));

        Assert.Equal(
            new Vector2(96 - 4, 64 - 12),
            LegacyFrameSelection.GetSecondaryAnchor(vehicle, new Vector2(96, 64), frame));
    }

    /// <summary>
    /// Carries an attached aircraft sprite on the anchor of the aircraft itself.
    /// </summary>
    [Fact]
    public void SecondaryAnchorOfAnAircraftIgnoresTheAttachmentPoint()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(125);
        var aircraft = new Aircraft(
            FixedVector2.FromPixels(96, 64),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        GameSpriteFrame frame = CreateFrameWithAttachmentPoint(new GameSpriteAttachmentPoint(0, -4, -12, 7));

        Assert.Equal(
            new Vector2(96, 64),
            LegacyFrameSelection.GetSecondaryAnchor(aircraft, new Vector2(96, 64), frame));
    }

    /// <summary>
    /// Leaves the secondary anchor on the primary anchor while the frame carries no attachment.
    /// </summary>
    /// <remarks>
    /// The primary sprites of the twelve turret buildings carry no attachment point at all.
    /// </remarks>
    [Fact]
    public void SecondaryAnchorWithoutAttachmentPointsUsesThePrimaryAnchor()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(103);
        var turret = new Tower(
            FixedVector2.FromPixels(96, 64),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId,
            TowerKind.GuardGun);
        var frame = new GameSpriteFrame(
            0,
            new Rectangle(0, 0, 1, 1),
            0,
            0,
            [],
            [],
            GameSpritePaletteBinding.LpkDefault,
            ["palette"]);

        Assert.Equal(
            new Vector2(96, 64),
            LegacyFrameSelection.GetSecondaryAnchor(turret, new Vector2(96, 64), frame));
    }

    /// <summary>
    /// Creates a one-pixel frame carrying exactly one attachment point.
    /// </summary>
    /// <param name="attachment">The attachment point the frame carries.</param>
    /// <returns>The frame used by the secondary anchor tests.</returns>
    private static GameSpriteFrame CreateFrameWithAttachmentPoint(GameSpriteAttachmentPoint attachment) =>
        new(
            0,
            new Rectangle(0, 0, 1, 1),
            0,
            0,
            [],
            [attachment],
            GameSpritePaletteBinding.LpkDefault,
            ["palette"]);
}
