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
using GameCoreLib.Render;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic mobile oil-extractor movement and deployment.
/// </summary>
public sealed class OilExtractorDeploymentTests
{
    /// <summary>
    /// Moves and transforms every faction's mobile oil extractor on its selected oil patch.
    /// </summary>
    /// <param name="vehicleDefinitionId">The mobile oil-extractor definition.</param>
    /// <param name="expectedBuildingDefinitionId">The deployed drillrig definition.</param>
    /// <param name="expectedBuildingSpriteId">The deployed drillrig sprite.</param>
    [Theory]
    [InlineData(45, 87, 186)]
    [InlineData(46, 88, 35)]
    [InlineData(47, 89, 114)]
    public void CommandMovesAndTransformsFactionOilExtractor(
        int vehicleDefinitionId,
        int expectedBuildingDefinitionId,
        int expectedBuildingSpriteId)
    {
        (LockstepGameState state, Vehicle vehicle, OilPatch oilPatch) =
            CreateDeploymentState(vehicleDefinitionId);
        oilPatch.RestoreOilState(42_500, isOilUnlimited: false);
        FixedVector2 initialPosition = vehicle.Position;
        GameCommand command = GameCommand.DeployOilExtractor(
            playerId: 1,
            sequence: 1,
            vehicle.Id,
            oilPatch.Id);

        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(1, [command]);
        while (state.CurrentTick < GameRules.TicksPerSecond * 2 &&
               vehicle.Position == initialPosition)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.NotEqual(initialPosition, vehicle.Position);
        Assert.Equal(UnitActionKind.DeployOilExtractor, vehicle.PendingActionKind);
        Assert.Equal(oilPatch.Id, vehicle.TargetEntityId);

        StructureEntity structure = AdvanceUntilDeployed(state, vehicle.Id);

        Assert.Equal(vehicle.Id, structure.Id);
        var anchorCell = oilPatch.AnchorCell;
        Assert.Equal(
            BuildingDefinitionCatalog.Get(expectedBuildingDefinitionId).Footprint.GetAnchorPosition(
                anchorCell.X,
                anchorCell.Y),
            structure.Position);
        Assert.Equal(expectedBuildingDefinitionId, structure.DefinitionId);
        Assert.Equal(expectedBuildingSpriteId, structure.SpriteId);
        Assert.Equal(StructureState.Transforming, structure.State);
        BuildingVisualLayer transformation = BuildingVisualResolver.Resolve(structure)
            .Single(layer => layer.Kind == BuildingVisualLayerKind.Base);
        Assert.Equal(expectedBuildingSpriteId, transformation.SpriteId);
        Assert.Equal(0, transformation.AnimationIndex);
        Assert.True(transformation.IsAnimated);
        Assert.Contains(state.Map.Entities, entity => entity.Id == oilPatch.Id);
        Assert.True(oilPatch.IsOccupied);
        Assert.Equal(structure.Id, oilPatch.OccupyingExtractorId);
        Building oilExtractor = Assert.IsType<Building>(structure);
        Assert.Equal(42_500, oilExtractor.OilContent);
        Assert.False(oilExtractor.IsOilUnlimited);

        int transformationDurationTicks = BuildingDefinitionCatalog
            .Get(structure.DefinitionId)
            .TransformationAnimation!
            .DurationTicks;
        for (int elapsed = 0; elapsed < transformationDurationTicks; elapsed++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.Equal(StructureState.Operational, structure.State);
    }

    /// <summary>Waits for the factory exit before driving a newly produced extractor to a distant source.</summary>
    [Fact]
    public void DeploymentOrderDuringProducerExitDoesNotTeleportToOilPatch()
    {
        (LockstepGameState state, Vehicle vehicle, OilPatch oilPatch) = CreateDeploymentState(45);
        FixedVector2 exitPosition = CellPosition(3, 7);
        vehicle.BeginLeavingProducer(exitPosition, timeoutTicks: 2);

        state.ApplyTick(1, [GameCommand.DeployOilExtractor(1, 1, vehicle.Id, oilPatch.Id)]);

        Assert.True(vehicle.IsLeavingProducer);
        Assert.Equal(exitPosition, vehicle.Destination);
        Assert.Equal(UnitActionKind.DeployOilExtractor, vehicle.PendingActionKind);

        state.ApplyTick(2, []);

        Assert.False(vehicle.IsLeavingProducer);
        Assert.Equal(exitPosition, vehicle.Position);
        Assert.Equal(oilPatch.Position, vehicle.Destination);
        Assert.False(oilPatch.IsOccupied);

        StructureEntity structure = AdvanceUntilDeployed(state, vehicle.Id);
        Assert.Equal(87, structure.DefinitionId);
        Assert.Equal(structure.Id, oilPatch.OccupyingExtractorId);
    }

    /// <summary>
    /// Returns the drillrig's remaining oil to its source after recycling or destruction.
    /// </summary>
    /// <param name="destroy">Whether the extractor is destroyed instead of recycled.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemovedDrillrigReturnsRemainingOilToPatch(bool destroy)
    {
        (LockstepGameState state, Vehicle vehicle, OilPatch oilPatch) = CreateDeploymentState(45);
        oilPatch.RestoreOilState(50_000, isOilUnlimited: false);
        state.ApplyTick(
            1,
            [GameCommand.DeployOilExtractor(1, 1, vehicle.Id, oilPatch.Id)]);
        Building drillrig = Assert.IsType<Building>(AdvanceUntilDeployed(state, vehicle.Id));
        int transformationDurationTicks = BuildingDefinitionCatalog
            .Get(drillrig.DefinitionId)
            .TransformationAnimation!
            .DurationTicks;
        for (int elapsed = 0; elapsed < transformationDurationTicks; elapsed++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.Equal(4_000, drillrig.ExtractOil(4_000));

        var buildingSystem = new BuildingSystem(state.Map);
        if (destroy)
        {
            buildingSystem.ApplyDamage(drillrig.Id, drillrig.MaximumHitPoints);
            while (state.Map.Entities.Contains(drillrig))
            {
                TestDestruction.AdvanceTick(state.Map, buildingSystem);
            }
        }
        else
        {
            buildingSystem.StartRecycling(drillrig.Id);
            while (state.Map.Entities.Contains(drillrig))
            {
                buildingSystem.AdvanceTick();
            }
        }

        Assert.False(oilPatch.IsOccupied);
        Assert.Equal(46_000, oilPatch.OilContent);
        Assert.False(oilPatch.IsOilUnlimited);
    }

    /// <summary>
    /// Preserves unlimited-oil behavior while the drillrig owns the source content.
    /// </summary>
    [Fact]
    public void UnlimitedOilPatchCreatesUnlimitedDrillrig()
    {
        (LockstepGameState state, Vehicle vehicle, OilPatch oilPatch) = CreateDeploymentState(47);
        oilPatch.RestoreOilState(OilPatch.MaximumOilContent, isOilUnlimited: true);
        state.ApplyTick(
            1,
            [GameCommand.DeployOilExtractor(1, 1, vehicle.Id, oilPatch.Id)]);
        Building drillrig = Assert.IsType<Building>(AdvanceUntilDeployed(state, vehicle.Id));

        Assert.Equal(400, drillrig.ExtractOil(400));
        Assert.Equal(OilPatch.MaximumOilContent, drillrig.OilContent);
        Assert.True(drillrig.IsOilUnlimited);

        new BuildingSystem(state.Map).ApplyDamage(drillrig.Id, drillrig.MaximumHitPoints);

        Assert.Equal(OilPatch.MaximumOilContent, oilPatch.OilContent);
        Assert.True(oilPatch.IsOilUnlimited);
    }

    /// <summary>
    /// Preserves an en-route oil deployment through snapshot recovery.
    /// </summary>
    [Fact]
    public void PendingDeploymentSurvivesSnapshotRecovery()
    {
        (LockstepGameState host, Vehicle vehicle, OilPatch oilPatch) = CreateDeploymentState(47);
        host.ApplyTick(
            1,
            [GameCommand.DeployOilExtractor(1, 1, vehicle.Id, oilPatch.Id)]);

        LockstepGameState recovered = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(host));
        Vehicle recoveredVehicle = Assert.Single(recovered.Map.Entities.OfType<Vehicle>());

        Assert.Equal(UnitActionKind.DeployOilExtractor, recoveredVehicle.PendingActionKind);
        Assert.Equal(oilPatch.Id, recoveredVehicle.TargetEntityId);
        Assert.Equal(GameStateHasher.Compute(host), GameStateHasher.Compute(recovered));

        const int maximumDeploymentTicks = 500;
        for (int elapsed = 0;
             elapsed < maximumDeploymentTicks && host.Map.Entities.OfType<Vehicle>().Any();
             elapsed++)
        {
            host.ApplyTick(host.CurrentTick + 1, []);
            recovered.ApplyTick(recovered.CurrentTick + 1, []);
        }

        Assert.Empty(host.Map.Entities.OfType<Vehicle>());
        StructureEntity hostStructure = Assert.Single(host.Map.Entities.OfType<StructureEntity>());
        StructureEntity recoveredStructure = Assert.Single(
            recovered.Map.Entities.OfType<StructureEntity>());
        Assert.Equal(89, hostStructure.DefinitionId);
        Assert.Equal(114, hostStructure.SpriteId);
        Assert.Equal(GameStateHasher.Compute(host), GameStateHasher.Compute(recovered));
        Assert.Equal(hostStructure.Id, recoveredStructure.Id);
    }

    /// <summary>
    /// Preserves the hidden oil source and its extractor relationship through snapshot recovery.
    /// </summary>
    [Fact]
    public void OccupiedOilPatchSurvivesSnapshotRecovery()
    {
        (LockstepGameState state, Vehicle vehicle, OilPatch oilPatch) = CreateDeploymentState(47);
        state.ApplyTick(
            1,
            [GameCommand.DeployOilExtractor(1, 1, vehicle.Id, oilPatch.Id)]);
        Building structure = Assert.IsType<Building>(AdvanceUntilDeployed(state, vehicle.Id));
        structure.ExtractOil(250);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        OilPatch restoredOilPatch = Assert.Single(restored.Map.Entities.OfType<OilPatch>());
        Building restoredExtractor = Assert.Single(restored.Map.Entities.OfType<Building>());

        Assert.True(restoredOilPatch.IsOccupied);
        Assert.Equal(structure.Id, restoredOilPatch.OccupyingExtractorId);
        Assert.Equal(structure.OilContent, restoredExtractor.OilContent);
        Assert.Equal(structure.IsOilUnlimited, restoredExtractor.IsOilUnlimited);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Rejects deployment commands without an owned compatible oil vehicle and oil patch.
    /// </summary>
    [Fact]
    public void DeploymentCommandRequiresOwnedCompatibleVehicleAndOilPatch()
    {
        (LockstepGameState state, Vehicle vehicle, OilPatch oilPatch) = CreateDeploymentState(45);
        UnitDefinition regularDefinition = UnitDefinitionCatalog.Get(54);
        var regularVehicle = new Vehicle(
            CellPosition(3, 3),
            regularDefinition.MaximumHitPoints,
            ownerId: 1,
            regularDefinition.DefinitionId,
            regularDefinition.SpriteId);
        state.Map.AddEntity(regularVehicle);

        Assert.False(state.IsCommandValid(
            GameCommand.DeployOilExtractor(2, 1, vehicle.Id, oilPatch.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.DeployOilExtractor(1, 2, regularVehicle.Id, oilPatch.Id)));
        Assert.False(state.IsCommandValid(
            GameCommand.DeployOilExtractor(1, 3, vehicle.Id, Guid.NewGuid())));
    }

    /// <summary>
    /// Deploys a mobile extractor that was ordered onto its source from inside its tile.
    /// </summary>
    /// <remarks>
    /// This is what ordering the deployment while the vehicle is still rolling looks like: the
    /// order arrives when the source is closer than half a tile, so the remaining pixels are all
    /// that is left of the route. Deployment needs the vehicle to stand exactly on the source, so
    /// a vehicle that cannot cover those pixels never becomes a drillrig.
    /// </remarks>
    [Fact]
    public void ExtractorOrderedFromInsideTheSourceTileStillDeploys()
    {
        (LockstepGameState state, Vehicle vehicle, OilPatch oilPatch) =
            CreateDeploymentState(vehicleDefinitionId: 45);
        vehicle.PlaceAt(
            FixedVector2.FromPixels(
                7 * MapTile.WidthInPixels,
                (7 * MapTile.HeightInPixels) - 15));

        state.ApplyTick(
            1,
            [GameCommand.DeployOilExtractor(playerId: 1, sequence: 1, vehicle.Id, oilPatch.Id)]);
        StructureEntity drillrig = AdvanceUntilDeployed(state, vehicle.Id);

        Assert.Equal(87, drillrig.DefinitionId);
        Assert.Equal(drillrig.Id, oilPatch.OccupyingExtractorId);
    }

    /// <summary>
    /// Gives up on an oil source another unit is standing on.
    /// </summary>
    /// <remarks>
    /// The same limit the tanker and repair-bay systems give a target. Waiting instead would
    /// park the vehicle in front of the source for the rest of the match, and the order would
    /// neither succeed nor visibly fail.
    /// </remarks>
    [Fact]
    public void ExtractorGivesUpOnAnOccupiedSource()
    {
        (LockstepGameState state, Vehicle vehicle, OilPatch oilPatch) =
            CreateDeploymentState(vehicleDefinitionId: 45);
        UnitDefinition blockerDefinition = UnitDefinitionCatalog.Get(6);
        var blocker = new Infantry(
            oilPatch.Position,
            blockerDefinition.MaximumHitPoints,
            ownerId: 1,
            blockerDefinition.DefinitionId,
            blockerDefinition.SpriteId);
        blocker.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000006"));
        state.Map.AddEntity(blocker);

        state.ApplyTick(
            1,
            [GameCommand.DeployOilExtractor(playerId: 1, sequence: 1, vehicle.Id, oilPatch.Id)]);
        for (int tick = 0; tick < 300 && vehicle.PendingActionKind is not null; tick++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.Null(vehicle.PendingActionKind);
        Assert.Contains(vehicle, state.Map.Entities);
        Assert.False(oilPatch.IsOccupied);
    }

    /// <summary>
    /// Advances a state until the identified vehicle has been replaced by a structure.
    /// </summary>
    /// <param name="state">The state being advanced.</param>
    /// <param name="vehicleId">The stable vehicle and replacement identifier.</param>
    /// <returns>The deployed transforming structure.</returns>
    private static StructureEntity AdvanceUntilDeployed(
        LockstepGameState state,
        Guid vehicleId)
    {
        const int maximumTicks = 500;
        for (int elapsed = 0; elapsed < maximumTicks; elapsed++)
        {
            StructureEntity? structure = state.Map.Entities
                .OfType<StructureEntity>()
                .FirstOrDefault(entity => entity.Id == vehicleId);
            if (structure is not null)
            {
                return structure;
            }

            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Vehicle? vehicle = state.Map.Entities.OfType<Vehicle>()
            .FirstOrDefault(entity => entity.Id == vehicleId);
        throw new Xunit.Sdk.XunitException(
            $"The mobile oil extractor did not deploy in time. Position={vehicle?.Position}, " +
            $"Destination={vehicle?.Destination}, Action={vehicle?.PendingActionKind}.");
    }

    /// <summary>
    /// Creates a state with one faction oil vehicle and a distant oil patch.
    /// </summary>
    /// <param name="vehicleDefinitionId">The mobile oil-extractor definition.</param>
    /// <returns>The state, vehicle, and target oil patch.</returns>
    private static (LockstepGameState State, Vehicle Vehicle, OilPatch OilPatch)
        CreateDeploymentState(int vehicleDefinitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        UnitDefinition definition = UnitDefinitionCatalog.Get(vehicleDefinitionId);
        var vehicle = new Vehicle(
            CellPosition(2, 7),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);
        vehicle.RestorePersistentState(
            new Guid("00000000-0000-0000-0000-000000000045"));
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(
                7 * MapTile.WidthInPixels + 24,
                7 * MapTile.HeightInPixels + 24),
            ownerId: 0,
            spriteId: 16);
        oilPatch.RestorePersistentState(
            new Guid("00000000-0000-0000-0000-000000000016"));
        state.Map.AddEntity(vehicle);
        state.Map.AddEntity(oilPatch);
        return (state, vehicle, oilPatch);
    }

    /// <summary>
    /// Converts one navigation cell to its exact world position.
    /// </summary>
    /// <param name="column">The zero-based cell column.</param>
    /// <param name="row">The zero-based cell row.</param>
    /// <returns>The cell's deterministic world position.</returns>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);
}
