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

using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that references into removed entities are cleared instead of ending a match.
/// </summary>
public sealed class EntityReferenceSanitizerTests
{
    private const int TankerDefinitionId = 48;
    private const int OilExtractorDefinitionId = 87;
    private const int EnergyBarrierDefinitionId = 118;

    /// <summary>
    /// Verifies that a unit forgets an action target that no longer exists.
    /// </summary>
    [Fact]
    public void UnitForgetsAVanishedActionTarget()
    {
        var map = new GameMap(32, 32);
        Vehicle unit = CreateTanker(TilePosition(4, 4), ownerId: 1, idValue: 1);
        map.AddEntity(unit);
        unit.RestorePendingAction(UnitActionKind.Attack, CreateId(99));

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(1, repairs);
        Assert.Null(unit.TargetEntityId);
        Assert.Null(unit.PendingActionKind);
    }

    /// <summary>
    /// Verifies that a unit forgets a transport that no longer exists.
    /// </summary>
    [Fact]
    public void UnitForgetsAVanishedTransport()
    {
        var map = new GameMap(32, 32);
        Vehicle unit = CreateTanker(TilePosition(4, 4), ownerId: 1, idValue: 1);
        map.AddEntity(unit);
        unit.SetContainerEntityId(CreateId(99));

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(1, repairs);
        Assert.Null(unit.ContainerEntityId);
    }

    /// <summary>
    /// Verifies that a unit stops giving way to a unit that no longer exists.
    /// </summary>
    [Fact]
    public void UnitStopsYieldingToAVanishedUnit()
    {
        var map = new GameMap(32, 32);
        Vehicle unit = CreateTanker(TilePosition(4, 4), ownerId: 1, idValue: 1);
        map.AddEntity(unit);
        unit.BeginYielding(CreateId(99));

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(1, repairs);
        Assert.Null(unit.YieldingToEntityId);
    }

    /// <summary>
    /// Verifies that a pylon drops the arc towards a destroyed neighbour.
    /// </summary>
    [Fact]
    public void PylonDropsAnArcTowardsAVanishedPartner()
    {
        var map = new GameMap(32, 32);
        Fence pylon = CreatePylon(TilePosition(4, 4), idValue: 1);
        Fence partner = CreatePylon(TilePosition(5, 4), idValue: 2);
        map.AddEntity(pylon);
        map.AddEntity(partner);
        pylon.ArcToRight = new FenceArc(partner.Id);
        pylon.ArcDown = new FenceArc(CreateId(99));

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(1, repairs);
        Assert.NotNull(pylon.ArcToRight);
        Assert.Null(pylon.ArcDown);
    }

    /// <summary>
    /// Verifies that an oil source is released when its extractor is gone.
    /// </summary>
    [Fact]
    public void OilSourceIsReleasedWhenItsExtractorVanished()
    {
        var map = new GameMap(32, 32);
        var oilPatch = new OilPatch(TilePosition(4, 4), ownerId: 0, spriteId: 16);
        map.AddEntity(oilPatch);
        oilPatch.RestoreOccupancy(CreateId(99));

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(1, repairs);
        Assert.Null(oilPatch.OccupyingExtractorId);
    }

    /// <summary>
    /// Verifies that one extractor cannot stay recorded on two oil sources.
    /// </summary>
    /// <remarks>
    /// The lower identifier keeps the extractor. The rule only has to be the same everywhere,
    /// because every peer of a lockstep match performs this repair on its own copy.
    /// </remarks>
    [Fact]
    public void DuplicateOccupancyKeepsOnlyOneOilSource()
    {
        var map = new GameMap(32, 32);
        Building extractor = CreateBuilding(
            OilExtractorDefinitionId,
            TilePosition(8, 8),
            ownerId: 1,
            idValue: 1);
        var first = new OilPatch(TilePosition(4, 4), ownerId: 0, spriteId: 16);
        var second = new OilPatch(TilePosition(6, 6), ownerId: 0, spriteId: 16);
        first.RestorePersistentState(CreateId(2));
        second.RestorePersistentState(CreateId(3));
        map.AddEntity(extractor);
        map.AddEntity(first);
        map.AddEntity(second);
        first.RestoreOccupancy(extractor.Id);
        second.RestoreOccupancy(extractor.Id);

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(1, repairs);
        Assert.Equal(extractor.Id, first.OccupyingExtractorId);
        Assert.Null(second.OccupyingExtractorId);
    }

    /// <summary>
    /// Verifies that a tanker stops travelling to a structure that no longer exists.
    /// </summary>
    [Fact]
    public void TankerStopsTravellingToAVanishedStructure()
    {
        var map = new GameMap(32, 32);
        Vehicle tanker = CreateTanker(TilePosition(4, 4), ownerId: 1, idValue: 1);
        map.AddEntity(tanker);
        tanker.AssignTankerRoute(
            TankerState.TravellingToOilExtractor,
            CreateId(99),
            TilePosition(8, 8));

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(1, repairs);
        Assert.Null(tanker.TankerTargetEntityId);
        Assert.Equal(TankerState.Idle, tanker.TankerState);
    }

    /// <summary>
    /// Verifies that a tanker keeps the half of its shuttle that still exists.
    /// </summary>
    [Fact]
    public void TankerKeepsTheSurvivingHalfOfItsShuttle()
    {
        var map = new GameMap(32, 32);
        Vehicle tanker = CreateTanker(TilePosition(4, 4), ownerId: 1, idValue: 1);
        Building extractor = CreateBuilding(
            OilExtractorDefinitionId,
            TilePosition(8, 8),
            ownerId: 1,
            idValue: 2);
        map.AddEntity(tanker);
        map.AddEntity(extractor);
        tanker.AssignTankerShuttle(extractor.Id, CreateId(99));

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(1, repairs);
        Assert.Equal(extractor.Id, tanker.AutomaticOilExtractorId);
        Assert.Null(tanker.AutomaticPowerStationId);
    }

    /// <summary>
    /// Verifies that an intact state is left exactly as it is.
    /// </summary>
    /// <remarks>
    /// This is the property that makes the repair safe to run inside every tick: on a healthy
    /// state it changes nothing, so it cannot move two peers apart.
    /// </remarks>
    [Fact]
    public void IntactStateIsLeftUnchanged()
    {
        var map = new GameMap(32, 32);
        Vehicle tanker = CreateTanker(TilePosition(4, 4), ownerId: 1, idValue: 1);
        Building extractor = CreateBuilding(
            OilExtractorDefinitionId,
            TilePosition(8, 8),
            ownerId: 1,
            idValue: 2);
        var oilPatch = new OilPatch(TilePosition(12, 12), ownerId: 0, spriteId: 16);
        oilPatch.RestorePersistentState(CreateId(3));
        map.AddEntity(tanker);
        map.AddEntity(extractor);
        map.AddEntity(oilPatch);
        oilPatch.RestoreOccupancy(extractor.Id);
        tanker.AssignTankerShuttle(extractor.Id, null);

        int repairs = EntityReferenceSanitizer.Sanitize(map);

        Assert.Equal(0, repairs);
        Assert.Equal(extractor.Id, oilPatch.OccupyingExtractorId);
        Assert.Equal(extractor.Id, tanker.AutomaticOilExtractorId);
    }

    /// <summary>
    /// Verifies that a repair also happens when a tick removes the referenced entity.
    /// </summary>
    [Fact]
    public void TickClearsAReferenceIntoARemovedEntity()
    {
        LockstepGameState state = CreateState();
        Vehicle unit = CreateTanker(TilePosition(4, 4), ownerId: 1, idValue: 1);
        Building target = CreateBuilding(
            OilExtractorDefinitionId,
            TilePosition(8, 8),
            ownerId: 2,
            idValue: 2);
        state.Map.AddEntity(unit);
        state.Map.AddEntity(target);
        unit.RestorePendingAction(UnitActionKind.Attack, target.Id);
        state.Map.RemoveEntities(entity => entity.Id == target.Id);

        state.ApplyTick(state.CurrentTick + 1, []);

        Assert.Null(unit.TargetEntityId);
    }

    /// <summary>
    /// Creates an empty two-player state with a map large enough for the fixtures.
    /// </summary>
    /// <returns>The prepared state.</returns>
    private static LockstepGameState CreateState()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            [
                new PlayerProductionState(1, GameSpriteFaction.Remnants, resources: 5000),
                new PlayerProductionState(2, GameSpriteFaction.Ashborn, resources: 5000),
            ],
            randomSeed: 4711);
        state.AttachGameplayMap(new GameMap(32, 32));
        return state;
    }

    /// <summary>Creates one tanker with a deterministic identity.</summary>
    /// <param name="position">The world position.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="idValue">The identity seed.</param>
    /// <returns>The created tanker.</returns>
    private static Vehicle CreateTanker(FixedVector2 position, int ownerId, int idValue)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(TankerDefinitionId);
        var tanker = new Vehicle(
            position,
            definition.MaximumHitPoints,
            ownerId,
            TankerDefinitionId,
            definition.SpriteId);
        tanker.RestorePersistentState(CreateId(idValue));
        return tanker;
    }

    /// <summary>Creates one structure with a deterministic identity.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="position">The world position.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="idValue">The identity seed.</param>
    /// <returns>The created structure.</returns>
    private static Building CreateBuilding(
        int definitionId,
        FixedVector2 position,
        int ownerId,
        int idValue)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            position,
            definition.MaximumHitPoints,
            ownerId,
            definitionId,
            definition.SpriteId);
        building.RestorePersistentState(CreateId(idValue));
        return building;
    }

    /// <summary>Creates one energy pylon with a deterministic identity.</summary>
    /// <param name="position">The world position.</param>
    /// <param name="idValue">The identity seed.</param>
    /// <returns>The created pylon.</returns>
    private static Fence CreatePylon(FixedVector2 position, int idValue)
    {
        var pylon = new Fence(
            position,
            maximumHitPoints: 7500,
            ownerId: 1,
            EnergyBarrierDefinitionId,
            spriteId: 250,
            FenceKind.EnergyBarrier);
        pylon.RestorePersistentState(CreateId(idValue));
        return pylon;
    }

    /// <summary>Gets the centre of one tile in world pixels.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The world position.</returns>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels + MapTile.WidthInPixels / 2,
            row * MapTile.HeightInPixels + MapTile.HeightInPixels / 2);

    /// <summary>Creates a deterministic identifier from a small number.</summary>
    /// <param name="value">The identity seed.</param>
    /// <returns>The created identifier.</returns>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 9;
        return new Guid(bytes);
    }
}
