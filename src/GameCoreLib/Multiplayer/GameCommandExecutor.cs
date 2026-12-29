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
using GameCoreLib.Docking;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Multiplayer;

/// <summary>Executes validated commands against the current map and production economy.</summary>
/// <remarks>Command sorting and validation belong to the match state; this class applies their effects in order.</remarks>
internal sealed class GameCommandExecutor
{
    private readonly GameMap _map;
    private readonly ProductionSystem _production;
    private readonly MultiplayerMatchState _match;

    /// <summary>Binds command execution to the state used by the current simulation tick.</summary>
    /// <param name="map">The current map, including replacements attached after loading a snapshot.</param>
    /// <param name="production">The production economy currently owned by the match.</param>
    /// <param name="match">The match holding the current alliances.</param>
    internal GameCommandExecutor(GameMap map, ProductionSystem production, MultiplayerMatchState match)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(production);
        ArgumentNullException.ThrowIfNull(match);
        _map = map;
        _production = production;
        _match = match;
    }

    /// <summary>
    /// Applies one validated command, then replaces any repair-bay order it supersedes.
    /// </summary>
    /// <param name="command">The command already validated against the current match state.</param>
    internal void ApplyCommand(GameCommand command)
    {
        switch (command.Kind)
        {
            case GameCommandKind.ActivateUnit:
                GetRequiredEntity<MobileEntity>(command.UnitId, command.PlayerId).Activate();
                break;
            case GameCommandKind.Attack:
                ApplyAttackCommand(command);
                break;

            case GameCommandKind.Move:
                ApplyMoveCommand(command);
                break;
            case GameCommandKind.StartProduct:
                ApplyStartProductCommand(command);
                break;
            case GameCommandKind.RebuildHeadquarters:
                _production.StartHeadquartersReconstruction(command.CreateProductionOrderId(),
                    command.PlayerId, command.DefinitionId, command.Destination, command.UnitId);
                break;
            case GameCommandKind.CancelProduction:
                _production.CancelOrder(command.UnitId, command.PlayerId);
                break;
            case GameCommandKind.StartBuildingUpgrade:
                _production.StartBuildingUpgrade(
                    CreateOrderId(command),
                    command.PlayerId,
                    command.UnitId,
                    command.TargetEntityId
                    ?? throw new InvalidDataException("An upgrade command has no target."));
                break;
            case GameCommandKind.DeployOilExtractor:
                ApplyOilExtractorDeploymentCommand(command);
                break;
            case GameCommandKind.DeployHeadquarters:
                new BuildingSystem(_map).DeployVehicle(command.UnitId);
                break;
            case GameCommandKind.RecycleBuilding:
                new BuildingSystem(_map).StartRecycling(command.UnitId);
                break;
            case GameCommandKind.StopMovement:
                ApplyStopMovementCommand(command);
                break;
            case GameCommandKind.PauseBuildingUpgrade:
                _production.PauseBuildingUpgrade(command.UnitId, command.PlayerId);
                break;
            case GameCommandKind.AssignTankerTarget:
                ApplyTankerTargetCommand(command);
                break;
            case GameCommandKind.DecreaseProductQuantity:
                _production.DecreaseProductQuantity(
                    command.PlayerId,
                    command.UnitId,
                    command.DefinitionId);
                break;
            case GameCommandKind.SavePrototypeDesign:
                _production.SavePrototypeDesign(
                    command.PlayerId,
                    command.UnitId,
                    command.PrototypeDesignSlot,
                    PrototypeConfiguration.FromConfigurationWord(
                        (ushort)command.PrototypeConfigurationWord));
                break;
            case GameCommandKind.StartPrototypeProduct:
                _production.StartPrototypeProduct(
                    CreateOrderId(command),
                    command.PlayerId,
                    command.UnitId,
                    command.PrototypeDesignSlot,
                    command.Quantity);
                break;
            case GameCommandKind.DecreasePrototypeQuantity:
                _production.DecreasePrototypeQuantity(
                    command.PlayerId,
                    command.UnitId,
                    command.PrototypeDesignSlot);
                break;
            case GameCommandKind.DebugSpawnUnit:
                _production.TryDeployCompletedUnit(
                    CreateOrderId(command),
                    command.PlayerId,
                    command.UnitId,
                    command.DefinitionId);
                break;
            case GameCommandKind.DebugUpgradeAllBuildings:
                _production.UpgradeAllBuildingsForDebug(command.PlayerId);
                break;
            case GameCommandKind.SetProducerRallyPoint:
                ApplyProducerRallyPointCommand(command);
                break;
            case GameCommandKind.RepairBuilding:
                ApplyBuildingRepairCommand(command);
                break;
            case GameCommandKind.RepairVehicle:
                ApplyRepairVehicleCommand(command);
                break;
            case GameCommandKind.RepairUnit:
                ApplyUnitRepairCommand(command);
                break;
            case GameCommandKind.EnterTransport:
                ApplyEnterTransportCommand(command);
                break;
            case GameCommandKind.AppendRouteWaypoint:
                ApplyAppendRouteWaypointCommand(command);
                break;
            case GameCommandKind.UnloadTransport:
                ApplyUnloadTransportCommand(command);
                break;
            case GameCommandKind.DeclareAlliance:
                ApplyAllianceDeclaration(command.PlayerId, command.DefinitionId);
                break;
            case GameCommandKind.EndAlliance:
                _match.EndAlliance(command.PlayerId, command.DefinitionId);
                break;
            default:
                throw new InvalidDataException("The command kind is unsupported.");
        }

        SuspendRepairBayOrderReplacedBy(command);
    }

    /// <summary>
    /// Lets a new order replace a running repair-bay order of the same vehicle.
    /// </summary>
    /// <remarks>
    /// This runs after the command was applied, so the destination it assigned is the one held
    /// back until the vehicle has driven out of the building. Commands that address a building
    /// never match a vehicle and are therefore filtered out by the lookup alone.
    /// </remarks>
    /// <param name="command">The command that was just applied.</param>
    private void SuspendRepairBayOrderReplacedBy(GameCommand command)
    {
        if (command.Kind == GameCommandKind.RepairVehicle)
        {
            return;
        }

        if (_map.TryGetEntity(command.UnitId, out GameEntity? entity) &&
            entity is Vehicle vehicle && vehicle.RepairBayState != RepairBayState.None)
        {
            vehicle.CancelRepairBayOrder();
        }
    }

    /// <summary>
    /// Applies one validated gathering-point change.
    /// </summary>
    /// <param name="command">The gathering-point command to apply.</param>
    /// <remarks>
    /// A quantity of zero clears the point, which is what the space key and a shift-click on
    /// the building itself send.
    /// </remarks>
    private void ApplyProducerRallyPointCommand(GameCommand command)
    {
        if (!_map.TryGetEntity(command.UnitId, out GameEntity? entity) ||
            entity is not Building producer ||
            producer.OwnerId != command.PlayerId ||
            !producer.ProducesMobileUnits)
        {
            throw new InvalidDataException(
                "A gathering-point command references no owned unit-producing building.");
        }

        producer.SetRallyPoint(command.Quantity == 0 ? null : command.Destination);
    }

    /// <summary>
    /// Applies one validated attack order.
    /// </summary>
    /// <param name="command">The attack command to apply.</param>
    private void ApplyAttackCommand(GameCommand command)
    {
        if (!_map.TryGetEntity(command.UnitId, out GameEntity? entity) ||
            entity is not (MobileEntity or Tower) || entity.OwnerId != command.PlayerId)
        {
            return;
        }

        if (command.TargetEntityId is null)
        {
            if (entity is Tower groundAttacker)
            {
                groundAttacker.AssignGroundAttack(command.Destination);
            }
            else
            {
                ((MobileEntity)entity).AssignGroundAttack(command.Destination);
            }
            return;
        }

        if (!_map.TryGetEntity(command.TargetEntityId.Value, out GameEntity? target))
        {
            return;
        }

        // A forced attack on an ally ends the alliance.
        if (target.OwnerId != command.PlayerId && _match.AreAllied(command.PlayerId, target.OwnerId))
        {
            _match.EndAlliance(command.PlayerId, target.OwnerId);
        }

        if (entity is Tower tower)
        {
            tower.AssignAttack(target.Id);
        }
        else
        {
            ((MobileEntity)entity).AssignAction(UnitActionKind.Attack, target.Id, target.Position);
        }
    }

    /// <summary>
    /// Records one alliance declaration and, when it completes an alliance, ends the fighting.
    /// </summary>
    /// <param name="playerId">The declaring player.</param>
    /// <param name="otherPlayerId">The addressed player.</param>
    /// <remarks>
    /// Automatic targeting stops by itself, but an explicit attack order may aim at an ally and
    /// would otherwise keep firing at the new partner.
    /// </remarks>
    private void ApplyAllianceDeclaration(int playerId, int otherPlayerId)
    {
        _match.DeclareAlliance(playerId, otherPlayerId);
        if (!_match.AreAllied(playerId, otherPlayerId))
        {
            return;
        }

        foreach (MobileEntity unit in _map.Entities.OfType<MobileEntity>())
        {
            if (unit.PendingActionKind == UnitActionKind.Attack &&
                unit.TargetEntityId is Guid targetId &&
                _map.TryGetEntity(targetId, out GameEntity? target) &&
                ((unit.OwnerId == playerId && target.OwnerId == otherPlayerId) ||
                 (unit.OwnerId == otherPlayerId && target.OwnerId == playerId)))
            {
                unit.CancelActionAndMovement();
            }
        }

        foreach (Tower tower in _map.Entities.OfType<Tower>())
        {
            if (tower.OrderedTargetEntityId is Guid targetId &&
                _map.TryGetEntity(targetId, out GameEntity? target) &&
                ((tower.OwnerId == playerId && target.OwnerId == otherPlayerId) ||
                 (tower.OwnerId == otherPlayerId && target.OwnerId == playerId)))
            {
                tower.ClearAttackOrder();
                tower.TargetEntityId = null;
            }
        }
    }

    /// <summary>
    /// Assigns one repair unit a reachable approach to its validated building target.
    /// </summary>
    /// <param name="command">The validated building-repair command.</param>
    private void ApplyBuildingRepairCommand(GameCommand command)
    {
        MobileEntity unit = GetRequiredEntity<MobileEntity>(command.UnitId, command.PlayerId);
        if (command.TargetEntityId is Guid targetId &&
            _map.TryGetEntity(targetId, out GameEntity? target) && target is TechBunker bunker)
        {
            if (TechBunkerPolicy.TryResolveApproach(_map, unit, bunker, out FixedVector2 approach))
            {
                unit.AssignAction(UnitActionKind.RepairBuilding, bunker.Id, approach);
            }
            else
            {
                unit.CancelActionAndMovement();
            }

            return;
        }

        StructureEntity building = GetRequiredEntity<StructureEntity>(command.TargetEntityId);
        var entryResolver = new BuildingRepairEntryResolver(_map);
        if (!entryResolver.TryResolveApproach(unit, building, out FixedVector2 approachPosition))
        {
            unit.CancelActionAndMovement();
            return;
        }

        unit.AssignAction(UnitActionKind.RepairBuilding, building.Id, approachPosition);
    }

    /// <summary>
    /// Points one validated repair prototype at the neighbour it should work on.
    /// </summary>
    /// <param name="command">The validated repair command.</param>
    /// <remarks>
    /// The order carries the target position as its destination, exactly like an attack order.
    /// <see cref="PrototypeRepairSystem"/> stops the vehicle as soon as the two footprints
    /// touch and keeps it moving while they do not.
    /// </remarks>
    private void ApplyUnitRepairCommand(GameCommand command)
    {
        MobileEntity unit = GetRequiredEntity<MobileEntity>(command.UnitId, command.PlayerId);
        GameEntity target = GetRequiredEntity<GameEntity>(command.TargetEntityId);
        unit.AssignAction(UnitActionKind.RepairUnit, target.Id, target.Position);
    }

    /// <summary>
    /// Points one validated unit at the transporter it should board.
    /// </summary>
    /// <param name="command">The validated boarding command.</param>
    private void ApplyEnterTransportCommand(GameCommand command)
    {
        MobileEntity passenger = GetRequiredEntity<MobileEntity>(command.UnitId, command.PlayerId);
        MobileEntity transporter = GetRequiredEntity<MobileEntity>(command.TargetEntityId);
        passenger.AssignAction(
            UnitActionKind.EnterTransport,
            transporter.Id,
            transporter.Position);
    }

    /// <summary>
    /// Adds one validated stop to the end of an owned unit's route.
    /// </summary>
    /// <param name="command">The validated route command.</param>
    private void ApplyAppendRouteWaypointCommand(GameCommand command)
    {
        MobileEntity unit = GetRequiredEntity<MobileEntity>(command.UnitId, command.PlayerId);
        unit.AppendRouteWaypoint(
            UnitNavigationGrid.GetWorldPosition(
                UnitNavigationGrid.GetCell(command.Destination)),
            command.MovementGroupId);
    }

    /// <summary>
    /// Puts the passengers of one validated transporter back on the map.
    /// </summary>
    /// <param name="command">The validated unload command.</param>
    private void ApplyUnloadTransportCommand(GameCommand command)
    {
        MobileEntity transporter = GetRequiredEntity<MobileEntity>(command.UnitId, command.PlayerId);
        if (TransportSystem.IsReadyToTransfer(transporter))
        {
            new TransportSystem(_map).Unload(transporter);
            return;
        }

        transporter.CompleteMovement();
        transporter.RequestUnload();
    }

    /// <summary>
    /// Sends one validated damaged vehicle towards the approach cell of its repair bay.
    /// </summary>
    /// <param name="command">The validated repair-bay command.</param>
    private void ApplyRepairVehicleCommand(GameCommand command)
    {
        Vehicle vehicle = GetRequiredEntity<Vehicle>(command.UnitId, command.PlayerId);
        Building repairBay = GetRequiredEntity<Building>(command.TargetEntityId);
        var resolver = new DockingPositionResolver(_map);
        if (!resolver.TryResolve(vehicle, repairBay, out DockingPositions positions))
        {
            return;
        }

        if (vehicle.IsTanker)
        {
            vehicle.ParkTanker();
        }

        vehicle.ResetRepairBay();
        vehicle.AssignRepairBayOrigin(UnitNavigationGrid.GetCell(vehicle.Position));
        vehicle.AssignRepairBayRoute(
            RepairBayState.TravellingToRepairBay,
            repairBay.Id,
            positions.ApproachPosition);
    }

    /// <summary>
    /// Applies one validated move command.
    /// </summary>
    /// <param name="command">The move command to apply.</param>
    private void ApplyMoveCommand(GameCommand command)
    {
        if (!_map.TryGetEntity(command.UnitId, out GameEntity? entity) ||
            entity is not MobileEntity unit || unit.OwnerId != command.PlayerId)
        {
            throw new InvalidDataException("A move command references a unit not owned by its player.");
        }

        // A new order replaces the one the unit was carrying, so a transporter that was still
        // coming down to unload keeps flying instead, and a unit driving a route drops the rest
        // of it. Only an air transport can hold the unload request across ticks, and only until
        // it has touched down.
        unit.ClearUnloadRequest();
        unit.ClearRoute();
        Point targetCell = UnitNavigationGrid.GetCell(command.Destination);
        FixedVector2 destination = UnitNavigationGrid.GetWorldPosition(targetCell);
        if (unit is Aircraft)
        {
            // An aircraft always ends its route on a cell it can touch down on.
            destination = AircraftLandingSiteResolver.ResolveDestination(
                _map,
                UnitDefinitionCatalog.Get(unit.DefinitionId),
                destination,
                unit.Id);
        }

        if (unit is Vehicle { IsTanker: true } tanker)
        {
            if (tanker.IsDockingAtStructure)
            {
                tanker.QueueManualTankerDestination(destination);
            }
            else
            {
                tanker.AssignManualTankerDestination(destination);
            }
        }
        else
        {
            if (command.MovementGroupId == 0)
            {
                unit.AssignDestination(destination);
            }
            else
            {
                unit.AssignGroupDestination(destination, command.MovementGroupId);
            }
        }
    }

    /// <summary>
    /// Cancels a tower's manual attack or stops a mobile unit while preserving its pending action.
    /// </summary>
    /// <param name="command">The validated stop-movement command.</param>
    private void ApplyStopMovementCommand(GameCommand command)
    {
        if (!_map.TryGetEntity(command.UnitId, out GameEntity? entity) ||
            entity is not (MobileEntity or Tower) || entity.OwnerId != command.PlayerId)
        {
            throw new InvalidDataException("A stop command references a unit not owned by its player.");
        }

        if (entity is Tower tower)
        {
            if (tower.TargetEntityId == tower.OrderedTargetEntityId)
            {
                tower.TargetEntityId = null;
            }

            tower.ClearAttackOrder();
            return;
        }

        var unit = (MobileEntity)entity;
        unit.ClearUnloadRequest();
        unit.ClearRoute();
        if (unit is Vehicle { IsTanker: true } tanker)
        {
            tanker.ParkTanker();
        }
        else
        {
            unit.CompleteMovement();
        }
    }

    /// <summary>
    /// Applies one validated player-selected structure target to a tanker.
    /// </summary>
    /// <param name="command">The validated tanker-target command.</param>
    private void ApplyTankerTargetCommand(GameCommand command)
    {
        Vehicle tanker = GetRequiredEntity<Vehicle>(command.UnitId, command.PlayerId);
        Building target = GetRequiredEntity<Building>(command.TargetEntityId);
        bool powerStation = TankerTargetPolicy.IsPowerStation(tanker, target);
        if (tanker.IsDockingAtStructure)
        {
            tanker.QueueManualTankerTarget(target.Id, powerStation);
        }
        else
        {
            tanker.AssignManualTankerTarget(target.Id, powerStation);
        }
        tanker.SetExplicitTankerRoute(command.Quantity == 1);
    }

    /// <summary>
    /// Assigns one mobile oil extractor to move to and deploy on an oil patch.
    /// </summary>
    /// <param name="command">The validated deployment command.</param>
    private void ApplyOilExtractorDeploymentCommand(GameCommand command)
    {
        Vehicle vehicle = GetRequiredEntity<Vehicle>(command.UnitId, command.PlayerId);
        OilPatch oilPatch = GetRequiredEntity<OilPatch>(command.TargetEntityId);
        vehicle.AssignAction(
            UnitActionKind.DeployOilExtractor,
            oilPatch.Id,
            oilPatch.Position);
    }

    /// <summary>
    /// Applies one validated unit- or building-production command.
    /// </summary>
    private void ApplyStartProductCommand(GameCommand command)
    {
        ProductionDefinition product = ProductionDefinitionCatalog.Get(command.DefinitionId);
        _production.StartProduct(
            CreateOrderId(command),
            command.PlayerId,
            command.UnitId,
            command.DefinitionId,
            command.Quantity,
            product.RequiresPlacement ? command.Destination : null,
            product.RequiresPlacement ? command.TargetEntityId : null);
    }

    /// <summary>
    /// Resolves a required entity by its indexed identifier, type, and optional owner.
    /// </summary>
    /// <typeparam name="T">The entity type required by the command.</typeparam>
    /// <param name="id">The referenced entity identifier.</param>
    /// <param name="ownerId">The required owner, or null when ownership is not checked.</param>
    /// <returns>The matching entity.</returns>
    /// <exception cref="InvalidOperationException">No entity satisfies the requirements.</exception>
    private T GetRequiredEntity<T>(Guid? id, int? ownerId = null) where T : GameEntity
    {
        if (id is Guid entityId &&
            _map.TryGetEntity(entityId, out GameEntity? entity) &&
            entity is T typedEntity &&
            (ownerId is null || typedEntity.OwnerId == ownerId))
        {
            return typedEntity;
        }

        throw new InvalidOperationException("Sequence contains no matching element");
    }

    /// <summary>
    /// Derives a stable production-order identifier from a player command.
    /// </summary>
    private static Guid CreateOrderId(GameCommand command)
        => command.CreateProductionOrderId();
}
