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
using GameCoreLib.Combat;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Navigation;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Validates the player commands of <see cref="LockstepGameState"/> before they enter a tick.
/// </summary>
public sealed partial class LockstepGameState
{
    /// <summary>
    /// Determines whether an alliance command addresses another player still in the match.
    /// </summary>
    private bool IsAllianceCommandValid(GameCommand command) =>
        command.UnitId == Guid.Empty &&
        command.Destination == FixedVector2.Zero &&
        command.TargetEntityId is null &&
        command.Quantity == 0 &&
        command.DefinitionId != command.PlayerId &&
        Match.Players.ContainsKey(command.PlayerId) &&
        Match.Players.ContainsKey(command.DefinitionId) &&
        !Match.IsEliminated(command.DefinitionId);

    /// <summary>
    /// Determines whether a debug building-upgrade command has the canonical empty payload.
    /// </summary>
    private bool IsDebugUpgradeAllBuildingsCommandValid(GameCommand command) =>
        DebugMode &&
        command.UnitId == Guid.Empty &&
        command.Destination == FixedVector2.Zero &&
        command.DefinitionId == 0 &&
        command.TargetEntityId is null &&
        command.Quantity == 0 &&
        Production.Players.ContainsKey(command.PlayerId);

    /// <summary>
    /// Determines whether a debug unit command addresses an allowed unit and owned producer.
    /// </summary>
    private bool IsDebugSpawnUnitCommandValid(GameCommand command)
    {
        if (!DebugMode ||
            command.Destination != FixedVector2.Zero ||
            command.TargetEntityId is not null ||
            command.Quantity != 0 ||
            !Production.Players.TryGetValue(command.PlayerId, out PlayerProductionState? player) ||
            !ProductionDefinitionCatalog.TryGet(
                command.DefinitionId,
                out ProductionDefinition? product) ||
            !DebugUnitSpawnCatalog.Contains(player.Faction, command.DefinitionId))
        {
            return false;
        }

        int producerDefinitionId = DebugUnitSpawnCatalog.GetProducerDefinitionId(
            player.Faction,
            product.Kind);
        return Map.TryGetEntity(command.UnitId, out GameEntity? entity) &&
            entity is Building building &&
            building.OwnerId == command.PlayerId &&
            building.DefinitionId == producerDefinitionId &&
            building.State == StructureState.Operational;
    }

    /// <summary>
    /// Determines whether a product command is valid without mutating simulation state.
    /// </summary>
    private bool IsStartProductCommandValid(GameCommand command)
    {
        if (command.Quantity <= 0 ||
            !ProductionDefinitionCatalog.TryGet(command.DefinitionId, out ProductionDefinition? product) ||
            !Production.Players.TryGetValue(command.PlayerId, out PlayerProductionState? player))
        {
            return false;
        }

        ProductionAvailability availability = new ProductionAvailabilityService(Map).Evaluate(
            player,
            product,
            command.UnitId);
        if (!availability.CanStart)
        {
            return false;
        }

        if (!product.RequiresPlacement)
        {
            return command.TargetEntityId is null &&
                ProductionSystem.CanQueue(
                    Production.GetProductQuantity(
                        command.PlayerId,
                        command.UnitId,
                        command.DefinitionId),
                    command.Quantity);
        }

        return command.Quantity == 1 &&
            command.TargetEntityId is Guid siteId &&
            siteId != Guid.Empty &&
            !Map.TryGetEntity(siteId, out _) &&
            new BuildingSystem(Map).CanPlace(
                product.DefinitionId,
                command.Destination,
                command.PlayerId);
    }

    /// <summary>Validates paid headquarters reconstruction without an existing producer.</summary>
    private bool IsRebuildHeadquartersCommandValid(GameCommand command) =>
        command.Quantity == 1 && command.TargetEntityId is null &&
        command.UnitId == GameCommand.CreateConstructionSiteId(command.PlayerId, command.Sequence) &&
        !Map.TryGetEntity(command.UnitId, out _) &&
        Production.Players.TryGetValue(command.PlayerId, out PlayerProductionState? player) &&
        HeadquartersReconstructionPolicy.CanStart(Map, player, command.DefinitionId, command.Destination);

    /// <summary>
    /// Determines whether an upgrade command references owned operational compatible buildings.
    /// </summary>
    private bool IsStartUpgradeCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not Guid targetId || targetId == Guid.Empty ||
            command.DefinitionId != 0 ||
            command.Quantity != 0 ||
            command.Destination != FixedVector2.Zero ||
            !Production.Players.TryGetValue(command.PlayerId, out PlayerProductionState? player))
        {
            return false;
        }

        return BuildingUpgradePolicy.Evaluate(
            Map,
            Production.Orders,
            player,
            command.UnitId,
            targetId).CanStart;
    }

    /// <summary>
    /// Determines whether a queue-decrease command references one owned queued unit order.
    /// </summary>
    /// <param name="command">The prospective queue-decrease command.</param>
    /// <returns>Whether one queued copy can be removed.</returns>
    private bool IsDecreaseProductQuantityCommandValid(GameCommand command) =>
        command.Quantity == 0 &&
        command.Destination == FixedVector2.Zero &&
        command.TargetEntityId is null &&
        Production.GetProductQuantity(
            command.PlayerId,
            command.UnitId,
            command.DefinitionId) > 0;

    /// <summary>
    /// Determines whether a design-save command carries a design the player may store.
    /// </summary>
    /// <param name="command">The prospective design-save command.</param>
    /// <returns>Whether the design can be saved on the addressed slot.</returns>
    private bool IsSavePrototypeDesignCommandValid(GameCommand command) =>
        command.DefinitionId == 0 &&
        command.Quantity == 0 &&
        command.Destination == FixedVector2.Zero &&
        command.TargetEntityId is null &&
        (uint)command.PrototypeConfigurationWord <= ushort.MaxValue &&
        PrototypeConfiguration.TryFromConfigurationWord(
            (ushort)command.PrototypeConfigurationWord,
            out PrototypeConfiguration configuration) &&
        Production.CanSavePrototypeDesign(
            command.PlayerId,
            command.UnitId,
            command.PrototypeDesignSlot,
            configuration);

    /// <summary>
    /// Determines whether a prototype production command addresses a buildable saved design.
    /// </summary>
    /// <param name="command">The prospective prototype production command.</param>
    /// <returns>Whether the design can be produced by the addressed factory.</returns>
    private bool IsStartPrototypeProductCommandValid(GameCommand command)
    {
        if (command.DefinitionId != 0 ||
            command.Quantity <= 0 ||
            command.Destination != FixedVector2.Zero ||
            command.TargetEntityId is not null ||
            command.PrototypeConfigurationWord != 0 ||
            !Production.Players.TryGetValue(command.PlayerId, out PlayerProductionState? player) ||
            !Production.PrototypeDesigns.TryGetDesign(
                command.UnitId,
                command.PrototypeDesignSlot,
                out PrototypeDesign design))
        {
            return false;
        }

        ProductionDefinition chassis = ProductionDefinitionCatalog.Get(
            PrototypeChassisResolver.GetDefinitionId(design.Configuration, player.Faction));
        return new ProductionAvailabilityService(Map)
                .Evaluate(player, chassis, command.UnitId)
                .CanStart &&
            ProductionSystem.CanQueue(
                Production.GetPrototypeQuantity(
                    command.PlayerId,
                    command.UnitId,
                    command.PrototypeDesignSlot),
                command.Quantity);
    }

    /// <summary>
    /// Determines whether a prototype queue decrease addresses a running order.
    /// </summary>
    /// <param name="command">The prospective prototype queue-decrease command.</param>
    /// <returns>Whether the addressed design currently has a queued copy.</returns>
    private bool IsDecreasePrototypeQuantityCommandValid(GameCommand command) =>
        command.DefinitionId == 0 &&
        command.Quantity == 0 &&
        command.Destination == FixedVector2.Zero &&
        command.TargetEntityId is null &&
        command.PrototypeConfigurationWord == 0 &&
        Production.GetPrototypeQuantity(
            command.PlayerId,
            command.UnitId,
            command.PrototypeDesignSlot) > 0;

    /// <summary>
    /// Determines whether a pause command references one active owned building upgrade.
    /// </summary>
    /// <param name="command">The prospective upgrade-pause command.</param>
    /// <returns>Whether the active upgrade can be paused.</returns>
    private bool IsPauseBuildingUpgradeCommandValid(GameCommand command) =>
        command.DefinitionId == 0 &&
        command.Quantity == 0 &&
        command.Destination == FixedVector2.Zero &&
        command.TargetEntityId is null &&
        Production.Orders.Any(order =>
            order.Id == command.UnitId &&
            order.PlayerId == command.PlayerId &&
            order.Kind == ProductionOrderKind.BuildingUpgrade &&
            !order.IsPaused);

    /// <summary>
    /// Determines whether an oil-extractor command references an owned compatible vehicle and oil patch.
    /// </summary>
    /// <param name="command">The prospective deployment command.</param>
    /// <returns>Whether the deterministic deployment order can be assigned.</returns>
    private bool IsOilExtractorDeploymentCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not Guid targetId ||
            targetId == Guid.Empty ||
            command.DefinitionId != 0 ||
            command.Quantity != 0 ||
            command.Destination != FixedVector2.Zero)
        {
            return false;
        }

        if (!Map.TryGetEntity(command.UnitId, out GameEntity? unitEntity) ||
            unitEntity is not Vehicle vehicle ||
            vehicle.OwnerId != command.PlayerId ||
            !Map.TryGetEntity(targetId, out GameEntity? targetEntity) ||
            targetEntity is not OilPatch ||
            !BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
                vehicle.DefinitionId,
                out BuildingDefinition? definition))
        {
            return false;
        }

        return definition.RequiresOilPatch &&
            definition.DeploymentVehicleSpriteId == vehicle.SpriteId;
    }

    /// <summary>
    /// Determines whether a tanker-target command references an owned compatible pair.
    /// </summary>
    /// <param name="command">The prospective tanker-target command.</param>
    /// <returns>Whether the player may assign the target.</returns>
    private bool IsTankerTargetCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not Guid targetId ||
            targetId == Guid.Empty ||
            command.DefinitionId != 0 ||
            command.Quantity is not (0 or 1) ||
            command.Destination != FixedVector2.Zero)
        {
            return false;
        }

        return Map.TryGetEntity(command.UnitId, out GameEntity? unitEntity) &&
            unitEntity is Vehicle tanker &&
            tanker.OwnerId == command.PlayerId &&
            tanker.IsTanker &&
            !tanker.IsDestroyed &&
            Map.TryGetEntity(targetId, out GameEntity? targetEntity) &&
            targetEntity is Building target &&
            TankerTargetPolicy.IsCompatible(tanker, target);
    }

    /// <summary>
    /// Determines whether a headquarters deployment command references an owned mobile headquarters
    /// that can be replaced at its current position.
    /// </summary>
    /// <param name="command">The prospective deployment command.</param>
    /// <returns>Whether the deterministic transformation can start.</returns>
    private bool IsHeadquartersDeploymentCommandValid(GameCommand command)
    {
        return command.DefinitionId == 0 &&
            command.Quantity == 0 &&
            command.Destination == FixedVector2.Zero &&
            command.TargetEntityId is null &&
            new BuildingSystem(Map).CanDeployHeadquarters(command.UnitId, command.PlayerId);
    }

    /// <summary>
    /// Determines whether a building-recycling command references an owned operational structure.
    /// </summary>
    /// <param name="command">The prospective recycling command.</param>
    /// <returns>Whether reverse construction can start.</returns>
    private bool IsBuildingRecyclingCommandValid(GameCommand command)
    {
        return command.DefinitionId == 0 &&
            command.Quantity == 0 &&
            command.Destination == FixedVector2.Zero &&
            command.TargetEntityId is null &&
            new BuildingSystem(Map).CanRecycleStructure(command.UnitId, command.PlayerId);
    }

    /// <summary>
    /// Validates one gathering-point change against ownership and the producer's purpose.
    /// </summary>
    /// <param name="command">The gathering-point command to validate.</param>
    /// <returns>Whether the change may be applied.</returns>
    /// <remarks>
    /// A quantity of zero clears the point and therefore carries no position; anything else
    /// sets one and has to name a point inside the map.
    /// </remarks>
    private bool IsProducerRallyPointCommandValid(GameCommand command)
    {
        if (command.DefinitionId != 0 ||
            command.TargetEntityId is not null ||
            command.Quantity is not (0 or 1))
        {
            return false;
        }

        if (command.Quantity == 0
            ? command.Destination != FixedVector2.Zero
            : !IsInsideMap(command.Destination))
        {
            return false;
        }

        return Map.TryGetEntity(command.UnitId, out GameEntity? entity) &&
            entity is Building building &&
            building.OwnerId == command.PlayerId &&
            !building.IsDestroyed &&
            building.ProducesMobileUnits;
    }

    /// <summary>
    /// Determines whether one position lies inside the map.
    /// </summary>
    /// <param name="position">The world position to test.</param>
    /// <returns>Whether the position is on the map.</returns>
    private bool IsInsideMap(FixedVector2 position) =>
        position.X >= Fixed64.Zero &&
        position.Y >= Fixed64.Zero &&
        position.X < Fixed64.FromInt32(Map.WidthInPixels) &&
        position.Y < Fixed64.FromInt32(Map.HeightInPixels);

    /// <summary>
    /// Validates one attack order against ownership, armament, and target state.
    /// </summary>
    /// <param name="command">The attack command to validate.</param>
    /// <returns>Whether the order may be applied.</returns>
    private bool IsAttackCommandValid(GameCommand command)
    {
        if (command.TargetEntityId == command.UnitId)
        {
            return false;
        }

        if (!Map.TryGetEntity(command.UnitId, out GameEntity? unitEntity) ||
            unitEntity is not DamageableEntity unit ||
            unit is not (MobileEntity or Tower { State: StructureState.Operational }) ||
            unit is Aircraft { Sortie.Unavailable: true } ||
            unit.OwnerId != command.PlayerId ||
            unit.IsDestroyed ||
            !CombatLoadoutResolver.TryResolve(unit, out CombatDefinition? definition) ||
            !definition.IsArmed)
        {
            return false;
        }

        if (command.TargetEntityId is not Guid targetId)
        {
            // A forced attack on bare ground needs nothing to stand there, only a point on
            // the map the unit can aim at.
            return IsInsideMap(command.Destination);
        }

        if (!Map.TryGetEntity(targetId, out GameEntity? target) ||
            !AttackEvaluator.IsAttackable(target, out _) ||
            !CombatArmamentResolver.CanEngage(unit, target) ||
            !FogOfWar.IsEntityVisible(command.PlayerId, target, Match))
        {
            return false;
        }

        bool isAllied = Match.AreAllied(command.PlayerId, target.OwnerId);
        return !isAllied || target.OwnerId == command.PlayerId || target is MobileEntity;
    }

    /// <summary>
    /// Validates one repair unit and owned damaged building pair.
    /// </summary>
    /// <param name="command">The prospective repair command.</param>
    /// <returns>Whether the repair order may be applied.</returns>
    private bool IsBuildingRepairCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not Guid targetId ||
            targetId == Guid.Empty ||
            targetId == command.UnitId ||
            command.Destination != FixedVector2.Zero ||
            command.DefinitionId != 0 ||
            command.Quantity != 0)
        {
            return false;
        }

        return Map.TryGetEntity(command.UnitId, out GameEntity? unitEntity) &&
            unitEntity is MobileEntity unit &&
            Map.TryGetEntity(targetId, out GameEntity? targetEntity) &&
            (targetEntity is StructureEntity building &&
                BuildingRepairPolicy.CanRepair(unit, command.PlayerId) &&
                BuildingRepairPolicy.CanRepair(building, command.PlayerId) ||
            targetEntity is TechBunker bunker && TechBunkerPolicy.CanEnter(unit, bunker, command.PlayerId));
    }

    /// <summary>
    /// Validates one repair prototype and the neighbour it should work on.
    /// </summary>
    /// <param name="command">The prospective repair command.</param>
    /// <returns>Whether the repair order may be applied.</returns>
    private bool IsUnitRepairCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not Guid targetId ||
            targetId == Guid.Empty ||
            targetId == command.UnitId ||
            command.Destination != FixedVector2.Zero ||
            command.DefinitionId != 0 ||
            command.Quantity != 0)
        {
            return false;
        }

        return Map.TryGetEntity(command.UnitId, out GameEntity? unitEntity) &&
            unitEntity is MobileEntity unit &&
            unit.OwnerId == command.PlayerId &&
            !unit.IsDestroyed &&
            PrototypeRepairSystem.IsRepairer(unit) &&
            Map.TryGetEntity(targetId, out GameEntity? target) &&
            PrototypeRepairSystem.CanBeRepaired(target, command.PlayerId) &&
            FogOfWar.IsEntityVisible(command.PlayerId, target, Match);
    }

    /// <summary>
    /// Validates one boarding order against ownership, room and visibility.
    /// </summary>
    /// <param name="command">The prospective boarding command.</param>
    /// <returns>Whether the boarding order may be applied.</returns>
    private bool IsEnterTransportCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not Guid transporterId ||
            transporterId == Guid.Empty ||
            transporterId == command.UnitId ||
            command.Destination != FixedVector2.Zero ||
            command.DefinitionId != 0 ||
            command.Quantity != 0)
        {
            return false;
        }

        return Map.TryGetEntity(command.UnitId, out GameEntity? passengerEntity) &&
            passengerEntity is MobileEntity passenger &&
            Map.TryGetEntity(transporterId, out GameEntity? transporterEntity) &&
            transporterEntity is MobileEntity transporter &&
            passenger.OwnerId == command.PlayerId &&
            transporter.OwnerId == command.PlayerId &&
            TransportSystem.GetCapacity(transporter) > 0 &&
            TransportSystem.CanCarry(Map, transporter, passenger);
    }

    /// <summary>
    /// Validates one route order against ownership, the map and the route's length.
    /// </summary>
    /// <param name="command">The prospective route command.</param>
    /// <returns>Whether the stop may be added.</returns>
    /// <remarks>
    /// The length cap is what keeps a peer from growing another player's route without end.
    /// </remarks>
    private bool IsAppendRouteWaypointCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not null ||
            command.DefinitionId != 0 ||
            command.Quantity != 0 ||
            command.MovementGroupId == 0)
        {
            return false;
        }

        return Map.TryGetEntity(command.UnitId, out GameEntity? unitEntity) &&
            unitEntity is MobileEntity unit &&
            unit.OwnerId == command.PlayerId &&
            !unit.IsDestroyed &&
            unit.RouteWaypoints.Count < GameRules.MaximumRouteWaypointCount &&
            IsInsideMap(command.Destination);
    }

    /// <summary>
    /// Validates one unload order against ownership and cargo.
    /// </summary>
    /// <param name="command">The prospective unload command.</param>
    /// <returns>Whether the unload order may be applied.</returns>
    private bool IsUnloadTransportCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not null ||
            command.Destination != FixedVector2.Zero ||
            command.DefinitionId != 0 ||
            command.Quantity != 0)
        {
            return false;
        }

        return Map.TryGetEntity(command.UnitId, out GameEntity? entity) &&
            entity is MobileEntity transporter &&
            transporter.OwnerId == command.PlayerId &&
            !transporter.IsDestroyed &&
            TransportSystem.GetPassengers(Map, transporter).Count > 0;
    }

    /// <summary>
    /// Validates one damaged vehicle and owned repair bay pair.
    /// </summary>
    /// <param name="command">The prospective repair-bay command.</param>
    /// <returns>Whether the repair-bay order may be applied.</returns>
    private bool IsRepairVehicleCommandValid(GameCommand command)
    {
        if (command.TargetEntityId is not Guid targetId ||
            targetId == Guid.Empty ||
            targetId == command.UnitId ||
            command.Destination != FixedVector2.Zero ||
            command.DefinitionId != 0 ||
            command.Quantity != 0)
        {
            return false;
        }

        return Map.TryGetEntity(command.UnitId, out GameEntity? unitEntity) &&
            unitEntity is MobileEntity unit &&
            Map.TryGetEntity(targetId, out GameEntity? targetEntity) &&
            targetEntity is Building repairBay &&
            RepairBayPolicy.CanBeRepaired(unit, command.PlayerId) &&
            RepairBayPolicy.IsUsable(repairBay, command.PlayerId);
    }
}
