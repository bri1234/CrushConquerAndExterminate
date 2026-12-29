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

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Describes one deterministic player action in a canonical payload shape.
/// </summary>
public readonly record struct GameCommand
{
    /// <summary>Derives the stable production-order identifier created by this command.</summary>
    /// <returns>The simulation's deterministic order identifier.</returns>
    public Guid CreateProductionOrderId()
    {
        Span<byte> bytes = stackalloc byte[16];
        bytes.Clear();
        BitConverter.TryWriteBytes(bytes, PlayerId);
        BitConverter.TryWriteBytes(bytes[4..], Sequence);
        bytes[8] = (byte)Kind;
        bytes[15] = 0x5A;
        return new Guid(bytes);
    }

    /// <summary>Gets the player issuing the command.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the player-local command sequence.</summary>
    public uint Sequence
    {
        get;
    }

    /// <summary>Gets the action encoded by the payload.</summary>
    public GameCommandKind Kind
    {
        get;
    }

    /// <summary>Gets the primary unit, producer, research building, or order identifier.</summary>
    public Guid UnitId
    {
        get;
    }

    /// <summary>Gets the move destination or direct building placement position.</summary>
    public FixedVector2 Destination
    {
        get;
    }

    /// <summary>
    /// Gets the product definition identifier for a start-product command, or the addressed
    /// player of an alliance command.
    /// </summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the construction site or upgrade target identifier.</summary>
    public Guid? TargetEntityId
    {
        get;
    }

    /// <summary>Gets the requested product quantity, or the explicit-route flag (0/1) for tanker endpoint commands.</summary>
    public int Quantity
    {
        get;
    }

    /// <summary>Gets the player-local movement group identifier, or zero outside group movement.</summary>
    public uint MovementGroupId
    {
        get;
    }

    /// <summary>
    /// Gets the addressed prototype design slot, or minus one outside a prototype command.
    /// </summary>
    public int PrototypeDesignSlot
    {
        get;
    }

    /// <summary>
    /// Gets the saved prototype configuration word, or zero outside a save command.
    /// </summary>
    public int PrototypeConfigurationWord
    {
        get;
    }

    /// <summary>
    /// Creates the existing move-command payload.
    /// </summary>
    public GameCommand(
        int playerId,
        uint sequence,
        Guid unitId,
        FixedVector2 destination,
        uint movementGroupId = 0)
        : this(
            playerId,
            sequence,
            GameCommandKind.Move,
            unitId,
            destination,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0,
            movementGroupId: movementGroupId)
    {
    }

    /// <summary>
    /// Creates a complete validated canonical command payload.
    /// </summary>
    public GameCommand(
        int playerId,
        uint sequence,
        GameCommandKind kind,
        Guid unitId,
        FixedVector2 destination,
        int definitionId,
        Guid? targetEntityId,
        int quantity,
        int prototypeDesignSlot = -1,
        int prototypeConfigurationWord = 0,
        uint movementGroupId = 0)
    {
        PlayerId = playerId;
        Sequence = sequence;
        Kind = kind;
        UnitId = unitId;
        Destination = destination;
        DefinitionId = definitionId;
        TargetEntityId = targetEntityId;
        Quantity = quantity;
        MovementGroupId = movementGroupId;
        PrototypeDesignSlot = prototypeDesignSlot;
        PrototypeConfigurationWord = prototypeConfigurationWord;
    }

    /// <summary>
    /// Creates a command that saves one prototype design on a factory slot.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    /// <param name="configurationWord">The condensed design to save.</param>
    /// <returns>The canonical design-save command.</returns>
    public static GameCommand SavePrototypeDesign(
        int playerId,
        uint sequence,
        Guid factoryEntityId,
        int designSlot,
        int configurationWord) =>
        new(
            playerId,
            sequence,
            GameCommandKind.SavePrototypeDesign,
            factoryEntityId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0,
            designSlot,
            configurationWord);

    /// <summary>
    /// Creates a command that produces the prototype design of one factory slot.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    /// <param name="quantity">The number of sequential copies.</param>
    /// <returns>The canonical prototype production command.</returns>
    public static GameCommand StartPrototypeProduct(
        int playerId,
        uint sequence,
        Guid factoryEntityId,
        int designSlot,
        int quantity = 1) =>
        new(
            playerId,
            sequence,
            GameCommandKind.StartPrototypeProduct,
            factoryEntityId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity,
            designSlot);

    /// <summary>
    /// Creates a command that removes one queued copy from a prototype order.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    /// <returns>The canonical prototype queue-decrease command.</returns>
    public static GameCommand DecreasePrototypeQuantity(
        int playerId,
        uint sequence,
        Guid factoryEntityId,
        int designSlot) =>
        new(
            playerId,
            sequence,
            GameCommandKind.DecreasePrototypeQuantity,
            factoryEntityId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0,
            designSlot);

    /// <summary>
    /// Creates a product command using a concrete producer and optional building site.
    /// </summary>
    public static GameCommand StartProduct(
        int playerId,
        uint sequence,
        Guid producerEntityId,
        int definitionId,
        int quantity = 1,
        FixedVector2? placementPosition = null,
        Guid? constructionSiteId = null) =>
        new(
            playerId,
            sequence,
            GameCommandKind.StartProduct,
            producerEntityId,
            placementPosition ?? FixedVector2.Zero,
            definitionId,
            constructionSiteId,
            quantity);

    /// <summary>Creates a paid reconstruction command whose actor is the new headquarters site.</summary>
    /// <param name="playerId">The player paying for reconstruction.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="definitionId">The headquarters definition.</param>
    /// <param name="position">The reconstruction position.</param>
    /// <returns>The command with a deterministic construction-site identifier.</returns>
    public static GameCommand RebuildHeadquarters(
        int playerId, uint sequence, int definitionId, FixedVector2 position) =>
        new(playerId, sequence, GameCommandKind.RebuildHeadquarters,
            CreateConstructionSiteId(playerId, sequence), position, definitionId,
            targetEntityId: null, quantity: 1);

    /// <summary>
    /// Creates a debug command that deploys one completed unit at a concrete producer.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="producerEntityId">The owned production building used as spawn source.</param>
    /// <param name="definitionId">The selected mobile-unit definition.</param>
    /// <returns>The canonical debug unit command.</returns>
    public static GameCommand DebugSpawnUnit(
        int playerId,
        uint sequence,
        Guid producerEntityId,
        int definitionId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.DebugSpawnUnit,
            producerEntityId,
            FixedVector2.Zero,
            definitionId,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a debug command that immediately upgrades all buildings owned by one player.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <returns>The canonical debug building-upgrade command.</returns>
    public static GameCommand DebugUpgradeAllBuildings(int playerId, uint sequence) =>
        new(
            playerId,
            sequence,
            GameCommandKind.DebugUpgradeAllBuildings,
            Guid.Empty,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a command that removes one queued copy from a unit production order.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="definitionId">The queued unit product.</param>
    /// <returns>The canonical queue-decrease command.</returns>
    public static GameCommand DecreaseProductQuantity(
        int playerId,
        uint sequence,
        Guid producerEntityId,
        int definitionId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.DecreaseProductQuantity,
            producerEntityId,
            FixedVector2.Zero,
            definitionId,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a declaration of an alliance with another player.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="otherPlayerId">The addressed player.</param>
    /// <returns>The canonical declaration command.</returns>
    public static GameCommand DeclareAlliance(int playerId, uint sequence, int otherPlayerId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.DeclareAlliance,
            Guid.Empty,
            FixedVector2.Zero,
            otherPlayerId,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a command that ends the alliance with another player.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="otherPlayerId">The addressed player.</param>
    /// <returns>The canonical command.</returns>
    public static GameCommand EndAlliance(int playerId, uint sequence, int otherPlayerId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.EndAlliance,
            Guid.Empty,
            FixedVector2.Zero,
            otherPlayerId,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a production cancellation command.
    /// </summary>
    public static GameCommand CancelProduction(int playerId, uint sequence, Guid orderId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.CancelProduction,
            orderId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a building upgrade command.
    /// </summary>
    public static GameCommand StartBuildingUpgrade(
        int playerId,
        uint sequence,
        Guid researchBuildingId,
        Guid targetBuildingId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.StartBuildingUpgrade,
            researchBuildingId,
            FixedVector2.Zero,
            definitionId: 0,
            targetBuildingId,
            quantity: 0);

    /// <summary>
    /// Creates a command that pauses one active building upgrade.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="orderId">The active upgrade-order identifier.</param>
    /// <returns>The canonical pause command.</returns>
    public static GameCommand PauseBuildingUpgrade(int playerId, uint sequence, Guid orderId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.PauseBuildingUpgrade,
            orderId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a mobile oil-extractor deployment command.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="vehicleId">The owned mobile oil extractor.</param>
    /// <param name="oilPatchId">The selected oil source.</param>
    /// <returns>The canonical deployment command.</returns>
    public static GameCommand DeployOilExtractor(
        int playerId,
        uint sequence,
        Guid vehicleId,
        Guid oilPatchId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.DeployOilExtractor,
            vehicleId,
            FixedVector2.Zero,
            definitionId: 0,
            oilPatchId,
            quantity: 0);

    /// <summary>
    /// Creates an attack order for one owned armed unit.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="unitId">The owned armed unit.</param>
    /// <param name="targetEntityId">The enemy unit or structure to attack.</param>
    /// <returns>The canonical attack command.</returns>
    public static GameCommand Attack(
        int playerId,
        uint sequence,
        Guid unitId,
        Guid targetEntityId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.Attack,
            unitId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId,
            quantity: 0);

    /// <summary>
    /// Creates an explicitly forced attack on one point of the map.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="unitId">The owned armed unit.</param>
    /// <param name="position">The point to fire at.</param>
    /// <returns>The canonical ground attack command.</returns>
    /// <remarks>
    /// The order carries no target entity. Nothing has to stand on the point: whoever is inside
    /// the blast when a shot lands takes the damage, and an oil source there catches fire.
    /// </remarks>
    public static GameCommand AttackGround(
        int playerId,
        uint sequence,
        Guid unitId,
        FixedVector2 position) =>
        new(
            playerId,
            sequence,
            GameCommandKind.Attack,
            unitId,
            position,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0);

    /// <summary>Creates an activation order for one owned dormant level unit.</summary>
    public static GameCommand ActivateUnit(int playerId, uint sequence, Guid unitId) =>
        new(playerId, sequence, GameCommandKind.ActivateUnit, unitId, FixedVector2.Zero,
            definitionId: 0, targetEntityId: null, quantity: 0);

    /// <summary>
    /// Creates a building-repair order for one owned repair unit.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="unitId">The owned Technician, Tinkerer, or Repair Drone.</param>
    /// <param name="buildingId">The owned damaged building to repair.</param>
    /// <returns>The canonical building-repair command.</returns>
    public static GameCommand RepairBuilding(
        int playerId,
        uint sequence,
        Guid unitId,
        Guid buildingId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.RepairBuilding,
            unitId,
            FixedVector2.Zero,
            definitionId: 0,
            buildingId,
            quantity: 0);

    /// <summary>
    /// Creates a repair order for one owned modular vehicle with a repair assembly.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="unitId">The owned repair prototype.</param>
    /// <param name="targetId">The owned damaged entity to repair.</param>
    /// <returns>The canonical repair command.</returns>
    public static GameCommand RepairUnit(
        int playerId,
        uint sequence,
        Guid unitId,
        Guid targetId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.RepairUnit,
            unitId,
            FixedVector2.Zero,
            definitionId: 0,
            targetId,
            quantity: 0);

    /// <summary>
    /// Creates a boarding order for one owned unit.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="unitId">The owned unit that should board.</param>
    /// <param name="transporterId">The owned transport prototype it boards.</param>
    /// <returns>The canonical boarding command.</returns>
    public static GameCommand EnterTransport(
        int playerId,
        uint sequence,
        Guid unitId,
        Guid transporterId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.EnterTransport,
            unitId,
            FixedVector2.Zero,
            definitionId: 0,
            transporterId,
            quantity: 0);

    /// <summary>
    /// Creates an unload order for one owned transport prototype.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="transporterId">The owned loaded transport prototype.</param>
    /// <returns>The canonical unload command.</returns>
    public static GameCommand UnloadTransport(
        int playerId,
        uint sequence,
        Guid transporterId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.UnloadTransport,
            transporterId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates an order that adds one stop to the end of an owned unit's route.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="unitId">The owned unit whose route grows.</param>
    /// <param name="destination">The new stop in world pixels.</param>
    /// <param name="pathId">The non-zero identifier shared by the route's units.</param>
    /// <returns>The canonical route command.</returns>
    /// <remarks>
    /// The route identifier travels in the movement-group field, which is unused by an order
    /// that names no group of its own.
    /// </remarks>
    public static GameCommand AppendRouteWaypoint(
        int playerId,
        uint sequence,
        Guid unitId,
        FixedVector2 destination,
        uint pathId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.AppendRouteWaypoint,
            unitId,
            destination,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0,
            movementGroupId: pathId);

    /// <summary>
    /// Creates a repair-bay order for one owned damaged vehicle.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="unitId">The owned damaged vehicle to repair.</param>
    /// <param name="repairBayId">The owned repair bay to drive into.</param>
    /// <returns>The canonical repair-bay command.</returns>
    public static GameCommand RepairVehicle(
        int playerId,
        uint sequence,
        Guid unitId,
        Guid repairBayId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.RepairVehicle,
            unitId,
            FixedVector2.Zero,
            definitionId: 0,
            repairBayId,
            quantity: 0);

    /// <summary>
    /// Creates a mobile-headquarters deployment command.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="vehicleId">The owned mobile headquarters.</param>
    /// <returns>The canonical deployment command.</returns>
    public static GameCommand DeployHeadquarters(
        int playerId,
        uint sequence,
        Guid vehicleId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.DeployHeadquarters,
            vehicleId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a building-recycling command.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="structureId">The owned operational structure to recycle.</param>
    /// <returns>The canonical recycling command.</returns>
    public static GameCommand RecycleBuilding(
        int playerId,
        uint sequence,
        Guid structureId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.RecycleBuilding,
            structureId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Stops a mobile unit without clearing its pending action or cancels a tower's manual attack.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="unitId">The owned mobile unit or tower to stop.</param>
    /// <returns>The canonical stop-movement command.</returns>
    public static GameCommand StopMovement(int playerId, uint sequence, Guid unitId) =>
        new(
            playerId,
            sequence,
            GameCommandKind.StopMovement,
            unitId,
            FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: 0);

    /// <summary>
    /// Creates a command that sets or clears the gathering point of one owned building.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="buildingId">The owned building producing mobile units.</param>
    /// <param name="rallyPoint">The gathering point, ignored when <paramref name="isSet"/> is false.</param>
    /// <param name="isSet">Whether a gathering point is set rather than cleared.</param>
    /// <returns>The canonical gathering-point command.</returns>
    public static GameCommand SetProducerRallyPoint(
        int playerId,
        uint sequence,
        Guid buildingId,
        FixedVector2 rallyPoint,
        bool isSet) =>
        new(
            playerId,
            sequence,
            GameCommandKind.SetProducerRallyPoint,
            buildingId,
            isSet ? rallyPoint : FixedVector2.Zero,
            definitionId: 0,
            targetEntityId: null,
            quantity: isSet ? 1 : 0);

    /// <summary>
    /// Creates a command that directs one tanker to a compatible owned structure.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence.</param>
    /// <param name="tankerId">The owned oil tanker.</param>
    /// <param name="targetBuildingId">The owned compatible oil extractor or power station.</param>
    /// <param name="explicitRoute">Whether missing route endpoints must await another explicit command.</param>
    /// <returns>The canonical tanker-target command.</returns>
    public static GameCommand AssignTankerTarget(
        int playerId,
        uint sequence,
        Guid tankerId,
        Guid targetBuildingId, bool explicitRoute = false) =>
        new(
            playerId,
            sequence,
            GameCommandKind.AssignTankerTarget,
            tankerId,
            FixedVector2.Zero,
            definitionId: 0,
            targetBuildingId,
            quantity: explicitRoute ? 1 : 0);

    /// <summary>
    /// Derives the construction-site identifier a building command has to carry.
    /// </summary>
    /// <param name="playerId">The player issuing the command.</param>
    /// <param name="sequence">The player-local command sequence of that command.</param>
    /// <returns>The deterministic identifier of the resulting construction site.</returns>
    /// <remarks>
    /// The site identifier has to be the same on every peer, so it is derived from the issuing
    /// player and its command sequence rather than generated. Both the human input path and
    /// computer players use this method, because two implementations of the same derivation
    /// would eventually disagree.
    /// </remarks>
    public static Guid CreateConstructionSiteId(int playerId, uint sequence)
    {
        Span<byte> bytes = stackalloc byte[16];
        bytes.Clear();
        BitConverter.TryWriteBytes(bytes, playerId);
        BitConverter.TryWriteBytes(bytes[4..], sequence);
        bytes[8] = 0xC1;
        bytes[15] = 0x7E;
        return new Guid(bytes);
    }
}
