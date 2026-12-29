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
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic mobile-headquarters transformation commands.
/// </summary>
public sealed class HeadquartersDeploymentTests
{
    /// <summary>
    /// Replaces every faction's mobile headquarters with its transforming building.
    /// </summary>
    /// <param name="vehicleDefinitionId">The mobile-headquarters definition.</param>
    /// <param name="expectedBuildingDefinitionId">The stationary-headquarters definition.</param>
    /// <param name="expectedBuildingSpriteId">The stationary-headquarters sprite.</param>
    [Theory]
    [InlineData(42, 72, 188)]
    [InlineData(43, 73, 37)]
    [InlineData(44, 74, 116)]
    public void CommandTransformsFactionHeadquarters(
        int vehicleDefinitionId,
        int expectedBuildingDefinitionId,
        int expectedBuildingSpriteId)
    {
        (LockstepGameState state, Vehicle vehicle) = CreateDeploymentState(
            vehicleDefinitionId,
            CellPosition(6, 6));
        GameCommand command = GameCommand.DeployHeadquarters(1, 1, vehicle.Id);

        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(1, [command]);

        Assert.DoesNotContain(state.Map.Entities, entity => entity is Vehicle);
        Building headquarters = Assert.Single(state.Map.Entities.OfType<Building>());
        Assert.Equal(vehicle.Id, headquarters.Id);
        Assert.Equal(vehicle.Position, headquarters.Position);
        Assert.Equal(expectedBuildingDefinitionId, headquarters.DefinitionId);
        Assert.Equal(expectedBuildingSpriteId, headquarters.SpriteId);
        Assert.Equal(StructureState.Transforming, headquarters.State);
        BuildingVisualLayer transformation = BuildingVisualResolver.Resolve(headquarters)
            .Single(layer => layer.Kind == BuildingVisualLayerKind.Base);
        Assert.Equal(expectedBuildingSpriteId, transformation.SpriteId);
        Assert.Equal(0, transformation.AnimationIndex);
        Assert.True(transformation.IsAnimated);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Rejects transformation when the complete building footprint does not fit suitable terrain.
    /// </summary>
    [Fact]
    public void CommandRequiresBuildableTerrainAndEnoughSpace()
    {
        (LockstepGameState blockedTerrainState, Vehicle blockedTerrainVehicle) =
            CreateDeploymentState(42, CellPosition(6, 6));
        for (int column = 0; column < blockedTerrainState.Map.WidthInTiles; column++)
        {
            for (int row = 0; row < blockedTerrainState.Map.HeightInTiles; row++)
            {
                blockedTerrainState.Map.Tiles[column, row].Terrain = TerrainAttribute.NoBuild;
            }
        }

        (LockstepGameState mapEdgeState, Vehicle mapEdgeVehicle) =
            CreateDeploymentState(42, CellPosition(0, 0));

        Assert.False(blockedTerrainState.IsCommandValid(
            GameCommand.DeployHeadquarters(1, 1, blockedTerrainVehicle.Id)));
        Assert.False(mapEdgeState.IsCommandValid(
            GameCommand.DeployHeadquarters(1, 1, mapEdgeVehicle.Id)));
    }

    /// <summary>
    /// Rejects transformation for foreign, obstructed, or non-headquarters vehicles.
    /// </summary>
    [Fact]
    public void CommandRequiresOwnedUnobstructedMobileHeadquarters()
    {
        FixedVector2 position = CellPosition(6, 6);
        (LockstepGameState state, Vehicle headquarters) = CreateDeploymentState(42, position);
        UnitDefinition regularDefinition = UnitDefinitionCatalog.Get(54);
        UnitDefinition infantryDefinition = UnitDefinitionCatalog.Get(6);
        var infantry = new Infantry(
            position,
            infantryDefinition.MaximumHitPoints,
            ownerId: 1,
            infantryDefinition.DefinitionId,
            infantryDefinition.SpriteId);
        state.Map.AddEntity(infantry);

        Assert.False(state.IsCommandValid(
            GameCommand.DeployHeadquarters(1, 1, headquarters.Id)));

        state.Map.RemoveEntity(infantry);
        var obstruction = new Vehicle(
            position,
            regularDefinition.MaximumHitPoints,
            ownerId: 1,
            regularDefinition.DefinitionId,
            regularDefinition.SpriteId);
        state.Map.AddEntity(obstruction);

        Assert.False(state.IsCommandValid(
            GameCommand.DeployHeadquarters(2, 2, headquarters.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.DeployHeadquarters(1, 3, headquarters.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.DeployHeadquarters(1, 4, obstruction.Id)));
    }

    /// <summary>
    /// Treats landed aircraft as building obstacles while airborne aircraft remain clear.
    /// </summary>
    [Fact]
    public void CommandIsBlockedOnlyByLandedAircraft()
    {
        FixedVector2 position = CellPosition(6, 6);
        (LockstepGameState state, Vehicle headquarters) = CreateDeploymentState(42, position);
        UnitDefinition aircraftDefinition = UnitDefinitionCatalog.Get(124);
        var aircraft = new Aircraft(
            position,
            aircraftDefinition.MaximumHitPoints,
            ownerId: 1,
            aircraftDefinition.DefinitionId,
            aircraftDefinition.SpriteId);
        state.Map.AddEntity(aircraft);
        GameCommand command = GameCommand.DeployHeadquarters(1, 1, headquarters.Id);

        Assert.Equal(AircraftFlightState.Parked, aircraft.FlightState);
        Assert.False(state.IsCommandValid(command));

        aircraft.RestoreFlightState(
            AircraftFlightState.Flying,
            Fixed64.FromInt32(64),
            flightStateElapsedTicks: 0);
        Assert.True(state.IsCommandValid(command));
    }

    /// <summary>
    /// Rejects a deployment payload containing fields not used by this command kind.
    /// </summary>
    [Fact]
    public void CommandRequiresCanonicalPayloadShape()
    {
        (LockstepGameState state, Vehicle vehicle) = CreateDeploymentState(
            42,
            CellPosition(6, 6));
        var command = new GameCommand(
            playerId: 1,
            sequence: 1,
            GameCommandKind.DeployHeadquarters,
            vehicle.Id,
            FixedVector2.FromPixels(1, 0),
            definitionId: 72,
            targetEntityId: Guid.NewGuid(),
            quantity: 1);

        Assert.False(state.IsCommandValid(command));
    }

    /// <summary>
    /// Creates a state containing one mobile headquarters.
    /// </summary>
    /// <param name="vehicleDefinitionId">The mobile-headquarters definition.</param>
    /// <param name="position">The vehicle's initial position.</param>
    /// <returns>The initialized state and vehicle.</returns>
    private static (LockstepGameState State, Vehicle Vehicle) CreateDeploymentState(
        int vehicleDefinitionId,
        FixedVector2 position)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        state.AttachGameplayMap(new GameMap(16, 16));
        UnitDefinition definition = UnitDefinitionCatalog.Get(vehicleDefinitionId);
        var vehicle = new Vehicle(
            position,
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        vehicle.RestorePersistentState(
            new Guid("00000000-0000-0000-0000-000000000042"));
        state.Map.AddEntity(vehicle);
        return (state, vehicle);
    }

    /// <summary>
    /// Converts a map cell to its exact world position.
    /// </summary>
    /// <param name="column">The zero-based cell column.</param>
    /// <param name="row">The zero-based cell row.</param>
    /// <returns>The deterministic cell position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);
}
