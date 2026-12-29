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

using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Microsoft.Xna.Framework;
using Xunit;

// The deprecated live gameplay lists stay covered while GameAi.Basic still reads them.
#pragma warning disable CCEAI001

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies what one computer player sees of the match situation.
/// </summary>
public sealed class AiWorldViewTests
{
    /// <summary>
    /// Verifies that own forces, hostile forces, and free oil are told apart.
    /// </summary>
    [Fact]
    public void OwnForcesEnemiesAndFreeOilAreSeparated()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle own = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            4,
            4,
            1);
        Infantry enemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            20,
            20,
            2);
        OilPatch oilPatch = AiTestScenario.AddOilPatch(state.Map, 10, 10, 1);

        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);

        Assert.Equal(own.Id, Assert.Single(world.OwnUnitObservations).Id);
        Assert.Empty(world.OwnStructureObservations);
        Assert.Equal(enemy.Id, Assert.Single(world.VisibleEnemyUnitObservations).Id);
        Assert.Equal(
            oilPatch.Id,
            Assert.Single(world.VisibleOilPatchObservations, patch => !patch.IsOccupied).Id);
        Assert.True(world.IsEnemy(2));
        Assert.False(world.IsEnemy(1));
        Assert.False(world.IsEnemy(0));
    }

    /// <summary>
    /// Verifies that a destroyed unit stops appearing as a target or as an own force.
    /// </summary>
    [Fact]
    public void DestroyedEntitiesDisappear()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry enemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            20,
            20,
            1);
        enemy.ApplyDamage(enemy.MaximumHitPoints);

        Assert.Empty(AiTestScenario.CreateWorldView(state, playerId: 1).VisibleEnemyUnitObservations);
    }

    /// <summary>
    /// Verifies that an ally is not mistaken for a target.
    /// </summary>
    [Fact]
    public void AlliesAreNotEnemies()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        state.ConfigureMatch(
            new Dictionary<int, int> { [1] = 1, [2] = 1 },
            MultiplayerVictoryMode.AllyWin);
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 20, 20, 1);

        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);

        Assert.Empty(world.VisibleEnemyUnitObservations);
        Assert.False(world.IsEnemy(2));
    }

    /// <summary>
    /// Verifies that team context and allied forces are exposed as immutable observations.
    /// </summary>
    [Fact]
    public void MatchContextAndAlliedObservationsAreSnapshots()
    {
        LockstepGameState state = AiTestScenario.CreateState(playerCount: 3);
        state.ConfigureMatch(
            new Dictionary<int, int> { [1] = 1, [2] = 1, [3] = 3 },
            MultiplayerVictoryMode.AllyWin);
        Infantry own = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        Infantry ally = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            8,
            8,
            2);
        Infantry enemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            3,
            12,
            12,
            3);

        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);
        FixedVector2 observedAllyPosition = Assert.Single(world.AlliedUnitObservations).Position;
        ally.Position = AiTestScenario.CellPosition(20, 20);
        own.Position = AiTestScenario.CellPosition(21, 21);
        enemy.Position = AiTestScenario.CellPosition(22, 22);

        Assert.Equal(MultiplayerVictoryMode.AllyWin, world.VictoryMode);
        Assert.Equal(
            [AiPlayerRelationship.Own, AiPlayerRelationship.Allied, AiPlayerRelationship.Enemy],
            world.Players.Select(player => player.Relationship));
        Assert.Equal(AiPlayerRelationship.Neutral, world.GetRelationship(ownerId: 0));
        Assert.Equal(observedAllyPosition, Assert.Single(world.AlliedUnitObservations).Position);
        Assert.NotEqual(ally.Position, Assert.Single(world.AlliedUnitObservations).Position);
        Assert.Equal(AiPlayerRelationship.Own, Assert.Single(world.OwnUnitObservations).Relationship);
        Assert.Equal(AiPlayerRelationship.Enemy, Assert.Single(world.VisibleEnemyUnitObservations).Relationship);
    }

    /// <summary>
    /// Verifies that the safe map facade retains terrain and visibility from its decision tick.
    /// </summary>
    [Fact]
    public void MapViewIsAnImmutableSnapshot()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        state.FogOfWar.Update(state.Map, state.Match);
        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);
        TerrainAttribute terrain = world.MapView.GetTerrain(4, 4);

        state.Map.Tiles[4, 4].Terrain = TerrainAttribute.Impassable;
        state.Map.RemoveEntities(entity => entity.OwnerId == 1);
        state.FogOfWar.Update(state.Map, state.Match);

        Assert.Equal(64, world.MapView.WidthInTiles);
        Assert.Equal(terrain, world.MapView.GetTerrain(4, 4));
        Assert.Equal(FogOfWarTileState.Visible, world.MapView.GetVisibility(4, 4));
        Assert.Equal(FogOfWarTileState.Explored, state.FogOfWar.GetTileState(1, 4, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.MapView.GetTerrain(-1, 0));
    }

    /// <summary>Creates honest or omniscient detached map snapshots on request.</summary>
    [Fact]
    public void MapSnapshotCanIgnoreFogOfWar()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 4,
            row: 4,
            entityIndex: 1);
        Infantry hiddenEnemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 2,
            column: 40,
            row: 40,
            entityIndex: 2);
        int buildingDefinitionId = BuildingDefinitionCatalog.All
            .First(definition => definition.Family == BuildingFamily.Normal)
            .Id;
        Building hiddenBuilding = AiTestScenario.AddBuilding(
            state.Map,
            buildingDefinitionId,
            ownerId: 2,
            column: 44,
            row: 40,
            entityIndex: 3);
        OilPatch hiddenOil = AiTestScenario.AddOilPatch(
            state.Map,
            column: 48,
            row: 40,
            entityIndex: 4);
        var hiddenTechBunker = new TechBunker(
            AiTestScenario.CellPosition(52, 40),
            ownerId: 0,
            spriteId: 0);
        state.Map.AddEntity(hiddenTechBunker);
        state.FogOfWar.Update(state.Map, state.Match);
        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);

        AiMapSnapshot honest = world.CreateMapSnapshot();
        AiMapSnapshot omniscient = world.CreateMapSnapshot(ignoreFogOfWar: true);

        Assert.False(honest.IgnoresFogOfWar);
        Assert.DoesNotContain(honest.MobileUnits, unit => unit.Id == hiddenEnemy.Id);
        Assert.DoesNotContain(honest.Structures, structure => structure.Id == hiddenBuilding.Id);
        Assert.DoesNotContain(honest.OilPatches, oilPatch => oilPatch.Id == hiddenOil.Id);
        Assert.DoesNotContain(honest.TechBunkers, bunker => bunker.Id == hiddenTechBunker.Id);
        Assert.Equal(FogOfWarTileState.Unexplored, honest.MapView.GetVisibility(40, 40));

        Assert.True(omniscient.IgnoresFogOfWar);
        Assert.Contains(omniscient.MobileUnits, unit => unit.Id == hiddenEnemy.Id);
        Assert.Contains(omniscient.Structures, structure => structure.Id == hiddenBuilding.Id);
        Assert.Contains(omniscient.OilPatches, oilPatch => oilPatch.Id == hiddenOil.Id);
        Assert.Contains(omniscient.TechBunkers, bunker => bunker.Id == hiddenTechBunker.Id);
        Assert.Equal(FogOfWarTileState.Visible, omniscient.MapView.GetVisibility(40, 40));
    }

    /// <summary>
    /// Verifies that current enemy observations do not reveal remembered structures outside sight.
    /// </summary>
    [Fact]
    public void EnemyObservationsRequireCurrentVisibility()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        Infantry observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            10,
            10,
            1);
        int buildingDefinitionId = BuildingDefinitionCatalog.All
            .First(definition => definition.Family == BuildingFamily.Normal)
            .Id;
        Building enemy = AiTestScenario.AddBuilding(
            state.Map,
            buildingDefinitionId,
            2,
            11,
            10,
            2);
        state.FogOfWar.Update(state.Map, state.Match);
        Assert.Equal(
            enemy.Id,
            Assert.Single(
                AiTestScenario.CreateWorldView(state, playerId: 1)
                    .VisibleEnemyStructureObservations).Id);

        observer.Position = AiTestScenario.CellPosition(40, 40);
        state.FogOfWar.Update(state.Map, state.Match);
        AiWorldView hiddenWorld = AiTestScenario.CreateWorldView(state, playerId: 1);

        Assert.Empty(hiddenWorld.VisibleEnemyStructureObservations);
        Assert.Equal(FogOfWarTileState.Explored, hiddenWorld.MapView.GetVisibility(11, 10));
    }

    /// <summary>Verifies that remembered oil sources expose no changing state outside sight.</summary>
    [Fact]
    public void OilObservationsRequireCurrentVisibility()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            playerCount: 2,
            randomSeed: 42,
            fogOfWarMode: MultiplayerFogOfWarMode.LineOfSight);
        Infantry observer = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            10,
            10,
            1);
        OilPatch oilPatch = AiTestScenario.AddOilPatch(state.Map, 11, 10, 2);
        state.FogOfWar.Update(state.Map, state.Match);
        Assert.Equal(
            oilPatch.Id,
            Assert.Single(AiTestScenario.CreateWorldView(state, 1).VisibleOilPatchObservations).Id);

        observer.Position = AiTestScenario.CellPosition(40, 40);
        state.FogOfWar.Update(state.Map, state.Match);
        oilPatch.ExtractOil(100);
        oilPatch.Ignite();

        Assert.True(state.FogOfWar.IsEntityVisible(1, oilPatch, state.Match));
        Assert.False(state.FogOfWar.IsEntityCurrentlyVisible(1, oilPatch, state.Match));
        Assert.Empty(AiTestScenario.CreateWorldView(state, 1).VisibleOilPatchObservations);
    }

    /// <summary>
    /// Verifies that observations expose own tanker state but hide an enemy's private route.
    /// </summary>
    [Fact]
    public void MobileObservationsDoNotRevealEnemyOrders()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle ownTanker = AiTestScenario.AddVehicle(state.Map, 48, 1, 5, 5, 1);
        Infantry enemy = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            10,
            10,
            2);
        FixedVector2 ownGroundTarget = AiTestScenario.CellPosition(20, 20);
        FixedVector2 ownRouteStop = AiTestScenario.CellPosition(21, 20);
        ownTanker.AssignGroundAttack(ownGroundTarget);
        ownTanker.AppendRouteWaypoint(ownRouteStop, pathId: 17);
        enemy.AssignGroundAttack(AiTestScenario.CellPosition(40, 40));
        enemy.AppendRouteWaypoint(AiTestScenario.CellPosition(41, 40), pathId: 19);
        enemy.AttackCooldownTicks = 7;
        enemy.SecondaryAttackCooldownTicks = 8;
        enemy.FiringTicks = 2;

        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);
        AiMobileObservation own = world.OwnUnitObservations.Single(unit => unit.Id == ownTanker.Id);
        AiMobileObservation hostile = Assert.Single(world.VisibleEnemyUnitObservations);

        Assert.True(own.IsOilTanker);
        Assert.Equal(ownGroundTarget, own.AttackGroundPosition);
        Assert.Equal([ownRouteStop], own.RouteWaypoints);
        Assert.Equal(17u, own.RoutePathId);
        Assert.Equal(hostile.Position, hostile.Destination);
        Assert.Null(hostile.PendingActionKind);
        Assert.Null(hostile.TargetEntityId);
        Assert.Null(hostile.AttackGroundPosition);
        Assert.Empty(hostile.RouteWaypoints);
        Assert.Equal(0u, hostile.RoutePathId);
        Assert.Null(hostile.TankerTargetEntityId);
        Assert.Equal(0, hostile.PrimaryAttackCooldownTicks);
        Assert.Equal(0, hostile.SecondaryAttackCooldownTicks);
        Assert.Equal(0, hostile.FiringTicks);
    }

    /// <summary>Verifies that private long-running unit and building operations are observable.</summary>
    [Fact]
    public void OwnObservationsContainLongRunningOperationState()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle tanker = AiTestScenario.AddVehicle(state.Map, 48, 1, 5, 5, 1);
        Vehicle repairVehicle = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            6,
            5,
            2);
        Infantry leavingUnit = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            7,
            5,
            3);
        Infantry suicideUnit = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            8,
            5,
            4);
        Building building = AiTestScenario.AddBuilding(state.Map, 75, 1, 12, 12, 5);
        Guid oilExtractorId = Guid.NewGuid();
        Guid powerStationId = Guid.NewGuid();
        Guid repairBayId = Guid.NewGuid();
        tanker.AssignTankerShuttle(oilExtractorId, powerStationId);
        tanker.AssignTankerRoute(
            TankerState.TravellingToOilExtractor,
            oilExtractorId,
            AiTestScenario.CellPosition(9, 5));
        repairVehicle.AssignRepairBayRoute(
            RepairBayState.TravellingToRepairBay,
            repairBayId,
            AiTestScenario.CellPosition(10, 5));
        leavingUnit.BeginLeavingProducer(AiTestScenario.CellPosition(9, 6), timeoutTicks: 20);
        suicideUnit.BeginSuicidePreparation(
            weaponId: 1,
            AiTestScenario.CellPosition(9, 7),
            rawAnimationSelector: 1);
        building.StartRepairOperation(ownerId: 1);

        AiWorldView world = AiTestScenario.CreateWorldView(state, 1);
        AiMobileObservation tankerObservation = world.OwnUnitObservations
            .Single(unit => unit.Id == tanker.Id);
        AiMobileObservation repairObservation = world.OwnUnitObservations
            .Single(unit => unit.Id == repairVehicle.Id);

        Assert.Equal(TankerState.TravellingToOilExtractor, tankerObservation.TankerState);
        Assert.Equal(TankerControlMode.Automatic, tankerObservation.TankerControlMode);
        Assert.Equal(oilExtractorId, tankerObservation.TankerOilExtractorId);
        Assert.Equal(powerStationId, tankerObservation.TankerPowerStationId);
        Assert.Equal(RepairBayState.TravellingToRepairBay, repairObservation.RepairBayState);
        Assert.Equal(repairBayId, repairObservation.RepairBayEntityId);
        Assert.True(world.OwnUnitObservations.Single(unit => unit.Id == leavingUnit.Id).IsLeavingProducer);
        Assert.True(world.OwnUnitObservations.Single(unit => unit.Id == suicideUnit.Id).IsPreparingSuicide);
        Assert.Equal(
            1,
            world.OwnStructureObservations.Single(structure => structure.Id == building.Id)
                .ActiveRepairOperationCount);
    }

    /// <summary>Verifies that visible structures do not reveal private production state.</summary>
    [Fact]
    public void StructureObservationsDoNotRevealEnemyOrders()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building enemy = AiTestScenario.AddBuilding(state.Map, 75, 2, 10, 10, 1);
        enemy.SetRallyPoint(AiTestScenario.CellPosition(20, 20));
        enemy.AttackCooldownTicks = 5;
        enemy.SecondaryAttackCooldownTicks = 6;
        enemy.FiringTicks = 2;

        AiStructureObservation hostile = Assert.Single(
            AiTestScenario.CreateWorldView(state, 1).VisibleEnemyStructureObservations);

        Assert.Null(hostile.RallyPoint);
        Assert.Null(hostile.TargetEntityId);
        Assert.Equal(0, hostile.OilContent);
        Assert.Equal(0, hostile.PrimaryAttackCooldownTicks);
        Assert.Equal(0, hostile.SecondaryAttackCooldownTicks);
        Assert.Equal(0, hostile.FiringTicks);
    }

    /// <summary>
    /// Verifies that the production queries follow the base actually standing on the map.
    /// </summary>
    [Fact]
    public void ProductionQueriesFollowTheDeployedBase()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle vehicle = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            8,
            8,
            1);
        AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 2, 30, 30, 2);

        Assert.Empty(AiTestScenario.CreateWorldView(state, playerId: 1).VisibleProducts);

        StructureEntity headquarters = DeployAndComplete(state, vehicle);
        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);
        ProductionDefinition product = world.VisibleProducts.First(
            definition => definition.ProducerDefinitionId == headquarters.DefinitionId);

        Assert.Equal(headquarters.Id, Assert.Single(world.OwnStructureObservations).Id);
        Assert.True(world.CanStart(product.DefinitionId));
        Assert.Equal(
            headquarters.Id,
            Assert.Single(world.FindProducers(product.DefinitionId)).Id);
        Assert.False(world.CanStart(productDefinitionId: -1));
        Assert.Empty(world.FindProducers(productDefinitionId: -1));
        Assert.Equal(
            ProductionBlockReason.WrongFaction,
            world.Evaluate(productDefinitionId: -1).BlockReason);
        Assert.Equal(
            ProductionBlockReason.None,
            world.Evaluate(product.DefinitionId).BlockReason);
    }

    /// <summary>
    /// Deploys one mobile headquarters and runs the match until the building is operational.
    /// </summary>
    /// <param name="state">The state to advance.</param>
    /// <param name="vehicle">The owned mobile headquarters.</param>
    /// <returns>The operational headquarters building.</returns>
    private static StructureEntity DeployAndComplete(LockstepGameState state, Vehicle vehicle)
    {
        state.ApplyTick(1, [GameCommand.DeployHeadquarters(1, 1, vehicle.Id)]);
        StructureEntity headquarters = state.Map.Entities
            .OfType<StructureEntity>()
            .Single(structure => structure.Id == vehicle.Id);
        int durationTicks = BuildingDefinitionCatalog
            .Get(headquarters.DefinitionId)
            .TransformationAnimation!
            .DurationTicks;
        for (int elapsed = 0; elapsed < durationTicks; elapsed++)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.Equal(StructureState.Operational, headquarters.State);
        return headquarters;
    }
}
