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

using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Ai;

/// <summary>
/// The only way a computer player changes the match: typed, validated, budgeted commands.
/// </summary>
/// <remarks>
/// <para>
/// One instance belongs to one decision. It hides the three things every computer player would
/// otherwise have to get right by itself: the per-player sequence numbering, the derived
/// construction-site identifier, and the formation and group identifier of a group move.
/// The instance must not be retained, used asynchronously, or passed to another thread. Calls
/// after <see cref="IPlayerAi.Think"/> returns are rejected as contract violations.
/// </para>
/// <para>
/// No method throws for a command the situation does not allow. Every method reports whether the
/// command was accepted, so a misjudged situation costs a computer player its turn instead of the
/// whole match. A rejected command still consumes a sequence number but no budget.
/// </para>
/// <para>
/// Every order a human can give to a whole selection has a <c>…Group</c> variant here, and it
/// costs one budget unit however many units it covers, because one player action is one budget
/// unit. Ordering a squad one unit at a time is therefore not merely slower than ordering it as a
/// squad — it costs as many times more budget as the squad has members.
/// </para>
/// </remarks>
public sealed class AiCommandIssuer
{
    private readonly LockstepGameState _state;
    private readonly AiDecisionScope _decisionScope;
    private readonly AiCommandSequenceSource _sequences;
    private readonly Func<GameCommand, bool> _submit;
    private int _remainingBudget;

    /// <summary>Gets the player slot every issued command belongs to.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets how many further commands this decision may issue.</summary>
    public int RemainingBudget => _remainingBudget;

    /// <summary>Gets how many commands this decision submitted successfully.</summary>
    internal int AcceptedCommandCount
    {
        get; private set;
    }

    /// <summary>Gets how many commands the game rules or the command sink rejected.</summary>
    internal int RejectedCommandCount
    {
        get; private set;
    }

    /// <summary>Gets how many commands were refused because the budget was used up.</summary>
    internal int BudgetExhaustedCommandCount
    {
        get; private set;
    }

    /// <summary>
    /// Creates the command sink of one decision.
    /// </summary>
    /// <param name="state">The current authoritative host state used for validation.</param>
    /// <param name="playerId">The issuing player slot.</param>
    /// <param name="sequences">The shared per-player sequence numbering.</param>
    /// <param name="submit">Adds one accepted command to the pending host tick.</param>
    /// <param name="commandBudget">The maximum number of commands this decision may issue.</param>
    /// <param name="decisionScope">The synchronous decision lifetime.</param>
    internal AiCommandIssuer(
        LockstepGameState state,
        int playerId,
        AiCommandSequenceSource sequences,
        Func<GameCommand, bool> submit,
        int commandBudget,
        AiDecisionScope decisionScope)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sequences);
        ArgumentNullException.ThrowIfNull(submit);
        ArgumentNullException.ThrowIfNull(decisionScope);
        ArgumentOutOfRangeException.ThrowIfNegative(commandBudget);
        _state = state;
        _decisionScope = decisionScope;
        _sequences = sequences;
        _submit = submit;
        _remainingBudget = commandBudget;
        PlayerId = playerId;
    }

    /// <summary>Reconstructs a missing headquarters through normal paid production.</summary>
    /// <param name="definitionId">The headquarters definition of the player's faction.</param>
    /// <param name="position">The reconstruction position.</param>
    /// <returns>The validated, budgeted submission result.</returns>
    public AiCommandResult RebuildHeadquarters(int definitionId, FixedVector2 position) =>
        TrySubmit(sequence => GameCommand.RebuildHeadquarters(PlayerId, sequence, definitionId, position));

    /// <summary>
    /// Sends one owned mobile unit to a destination.
    /// </summary>
    /// <param name="unitId">The owned mobile unit.</param>
    /// <param name="destination">The destination in world pixels.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult Move(Guid unitId, FixedVector2 destination) =>
        TrySubmit(sequence => new GameCommand(PlayerId, sequence, unitId, destination));

    /// <summary>
    /// Sends several owned mobile units to one destination as a formation.
    /// </summary>
    /// <param name="units">The owned mobile units that should move together.</param>
    /// <param name="destination">The group destination in world pixels.</param>
    /// <returns>The structured result for every formation member.</returns>
    /// <remarks>
    /// The individual destinations come from the same formation planner the human input path uses,
    /// and a group large enough to qualify shares a flow field just like a player-issued move.
    /// </remarks>
    internal AiGroupCommandResult MoveGroup(
        IEnumerable<MobileEntity> units,
        FixedVector2 destination)
    {
        _decisionScope.EnsureActive();
        ArgumentNullException.ThrowIfNull(units);
        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            _state.Map,
            units,
            destination);
        uint movementGroupId = targets.Count >= FlowFieldGroupCatalog.MinimumUnitCount
            ? checked(_sequences.Peek(PlayerId) + 1)
            : 0;
        return TrySubmitGroup(targets.Select(target =>
            (target.UnitId, (Func<uint, GameCommand>)(sequence => new GameCommand(
                PlayerId,
                sequence,
                target.UnitId,
                target.Destination,
                movementGroupId)))));
    }

    /// <summary>
    /// Sends several owned mobile units identified by their entity IDs to one destination as a
    /// formation.
    /// </summary>
    /// <param name="unitIds">The owned mobile-unit identifiers that should move together.</param>
    /// <param name="destination">The group destination in world pixels.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    /// <remarks>
    /// Unknown and non-mobile identifiers are ignored. This overload lets an external computer
    /// player issue a group order from immutable observations without access to live entities.
    /// </remarks>
    public AiGroupCommandResult MoveGroup(IEnumerable<Guid> unitIds, FixedVector2 destination)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        Guid[] requestedIds = unitIds.Distinct().ToArray();
        return CompleteGroupResult(
            requestedIds,
            MoveGroup(ResolveUnits(requestedIds), destination));
    }

    /// <summary>
    /// Orders one owned armed unit to attack an enemy.
    /// </summary>
    /// <param name="unitId">The owned armed unit.</param>
    /// <param name="targetEntityId">The enemy unit or structure to attack.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult Attack(Guid unitId, Guid targetEntityId) =>
        TrySubmit(sequence => GameCommand.Attack(PlayerId, sequence, unitId, targetEntityId));

    /// <summary>
    /// Orders several owned armed units to attack the same enemy as one action.
    /// </summary>
    /// <remarks>
    /// A human selects a squad and clicks once, and this costs the same single budget unit. A
    /// computer player that loops over <see cref="Attack"/> instead pays per unit for no reason.
    /// </remarks>
    /// <param name="unitIds">The owned armed units that should engage together.</param>
    /// <param name="targetEntityId">The enemy unit or structure to attack.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult AttackGroup(IEnumerable<Guid> unitIds, Guid targetEntityId)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        return TrySubmitGroup(unitIds.Distinct().Select(unitId =>
            (unitId, (Func<uint, GameCommand>)(sequence => GameCommand.Attack(
                PlayerId,
                sequence,
                unitId,
                targetEntityId)))));
    }

    /// <summary>
    /// Stops several owned mobile units where they stand as one action.
    /// </summary>
    /// <param name="unitIds">The owned mobile units that should stop.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult StopGroup(IEnumerable<Guid> unitIds)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        return TrySubmitGroup(unitIds.Distinct().Select(unitId =>
            (unitId, (Func<uint, GameCommand>)(sequence =>
                GameCommand.StopMovement(PlayerId, sequence, unitId)))));
    }

    /// <summary>
    /// Orders one owned armed unit to attack a position even when no entity is there.
    /// </summary>
    /// <param name="unitId">The owned armed unit.</param>
    /// <param name="position">The point to fire at in world pixels.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult AttackGround(Guid unitId, FixedVector2 position) =>
        TrySubmit(sequence => GameCommand.AttackGround(PlayerId, sequence, unitId, position));

    /// <summary>
    /// Orders several owned armed units to fire at the same position as one action.
    /// </summary>
    /// <param name="unitIds">The owned armed units that should fire.</param>
    /// <param name="position">The point to fire at in world pixels.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult AttackGroundGroup(
        IEnumerable<Guid> unitIds,
        FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        return TrySubmitGroup(unitIds.Distinct().Select(unitId =>
            (unitId, (Func<uint, GameCommand>)(sequence => GameCommand.AttackGround(
                PlayerId,
                sequence,
                unitId,
                position)))));
    }

    /// <summary>
    /// Adds one destination to the end of an owned mobile unit's route.
    /// </summary>
    /// <param name="unitId">The owned mobile unit.</param>
    /// <param name="destination">The new route stop in world pixels.</param>
    /// <param name="pathId">The non-zero identifier shared by the route's units.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult AppendRouteWaypoint(
        Guid unitId,
        FixedVector2 destination,
        uint pathId) =>
        TrySubmit(sequence => GameCommand.AppendRouteWaypoint(
            PlayerId,
            sequence,
            unitId,
            destination,
            pathId));

    /// <summary>
    /// Adds one formation stop to the end of the shared route of several owned mobile units.
    /// </summary>
    /// <remarks>
    /// A route belongs to the units that share its identifier, which is what the <c>pathId</c>
    /// parameter of the single-unit overload already says. Laying one out is therefore a group
    /// action, and the individual stops come from the same formation planner the human input path
    /// uses, so a routed squad arrives spread out rather than stacked on one tile.
    /// </remarks>
    /// <param name="unitIds">The owned mobile units sharing the route.</param>
    /// <param name="destination">The new route stop in world pixels.</param>
    /// <param name="pathId">The non-zero identifier shared by the route's units.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult AppendRouteWaypointGroup(
        IEnumerable<Guid> unitIds,
        FixedVector2 destination,
        uint pathId)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        Guid[] requestedIds = unitIds.Distinct().ToArray();
        IReadOnlyList<UnitMoveTarget> targets = UnitFormationPlanner.CreateTargets(
            _state.Map,
            ResolveUnits(requestedIds),
            destination);
        return CompleteGroupResult(
            requestedIds,
            TrySubmitGroup(targets.Select(target =>
                (target.UnitId, (Func<uint, GameCommand>)(sequence =>
                    GameCommand.AppendRouteWaypoint(
                        PlayerId,
                        sequence,
                        target.UnitId,
                        target.Destination,
                        pathId))))));
    }

    /// <summary>Releases one owned dormant level unit for normal play.</summary>
    public AiCommandResult ActivateUnit(Guid unitId) =>
        TrySubmit(sequence => GameCommand.ActivateUnit(PlayerId, sequence, unitId));

    /// <summary>Sends a technician into an unused technology bunker through the shared entry action.</summary>
    public AiCommandResult EnterTechBunker(Guid unitId, Guid bunkerId) => RepairBuilding(unitId, bunkerId);

    /// <summary>
    /// Sends one owned repair unit to repair an owned damaged building.
    /// </summary>
    /// <param name="unitId">The owned Technician, Tinkerer, or Repair Drone.</param>
    /// <param name="buildingId">The owned damaged building.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult RepairBuilding(Guid unitId, Guid buildingId) =>
        TrySubmit(sequence => GameCommand.RepairBuilding(
            PlayerId,
            sequence,
            unitId,
            buildingId));

    /// <summary>
    /// Sends several owned repair units to the same owned damaged building as one action.
    /// </summary>
    /// <param name="unitIds">The owned Technicians, Tinkerers, or Repair Drones.</param>
    /// <param name="buildingId">The owned damaged building.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult RepairBuildingGroup(IEnumerable<Guid> unitIds, Guid buildingId)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        return TrySubmitGroup(unitIds.Distinct().Select(unitId =>
            (unitId, (Func<uint, GameCommand>)(sequence => GameCommand.RepairBuilding(
                PlayerId,
                sequence,
                unitId,
                buildingId)))));
    }

    /// <summary>
    /// Orders one owned repair prototype to repair an owned damaged entity.
    /// </summary>
    /// <param name="unitId">The owned modular vehicle with a repair assembly.</param>
    /// <param name="targetId">The owned damaged entity to repair.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult RepairUnit(Guid unitId, Guid targetId) =>
        TrySubmit(sequence => GameCommand.RepairUnit(PlayerId, sequence, unitId, targetId));

    /// <summary>
    /// Orders several owned repair prototypes onto the same owned damaged entity as one action.
    /// </summary>
    /// <param name="unitIds">The owned modular vehicles with a repair assembly.</param>
    /// <param name="targetId">The owned damaged entity to repair.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult RepairUnitGroup(IEnumerable<Guid> unitIds, Guid targetId)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        return TrySubmitGroup(unitIds.Distinct().Select(unitId =>
            (unitId, (Func<uint, GameCommand>)(sequence => GameCommand.RepairUnit(
                PlayerId,
                sequence,
                unitId,
                targetId)))));
    }

    /// <summary>
    /// Sends one owned damaged vehicle to an owned repair bay.
    /// </summary>
    /// <param name="unitId">The owned damaged vehicle.</param>
    /// <param name="repairBayId">The owned repair bay.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult RepairVehicle(Guid unitId, Guid repairBayId) =>
        TrySubmit(sequence => GameCommand.RepairVehicle(
            PlayerId,
            sequence,
            unitId,
            repairBayId));

    /// <summary>
    /// Sends several owned damaged vehicles to the same owned repair bay as one action.
    /// </summary>
    /// <param name="unitIds">The owned damaged vehicles.</param>
    /// <param name="repairBayId">The owned repair bay.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult RepairVehicleGroup(IEnumerable<Guid> unitIds, Guid repairBayId)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        return TrySubmitGroup(unitIds.Distinct().Select(unitId =>
            (unitId, (Func<uint, GameCommand>)(sequence => GameCommand.RepairVehicle(
                PlayerId,
                sequence,
                unitId,
                repairBayId)))));
    }

    /// <summary>
    /// Orders one owned unit to board an owned transporter.
    /// </summary>
    /// <param name="unitId">The owned unit that should board.</param>
    /// <param name="transporterId">The owned transporter.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult EnterTransport(Guid unitId, Guid transporterId) =>
        TrySubmit(sequence => GameCommand.EnterTransport(
            PlayerId,
            sequence,
            unitId,
            transporterId));

    /// <summary>
    /// Orders several owned units to board the same owned transporter as one action.
    /// </summary>
    /// <remarks>
    /// Loading a transporter is the clearest case for a group order: a full load is as many
    /// commands as the transporter has capacity, which alone can exhaust the decision budget of
    /// an average skill level.
    /// </remarks>
    /// <param name="unitIds">The owned units that should board.</param>
    /// <param name="transporterId">The owned transporter.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult EnterTransportGroup(
        IEnumerable<Guid> unitIds,
        Guid transporterId)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        return TrySubmitGroup(unitIds.Distinct().Select(unitId =>
            (unitId, (Func<uint, GameCommand>)(sequence => GameCommand.EnterTransport(
                PlayerId,
                sequence,
                unitId,
                transporterId)))));
    }

    /// <summary>
    /// Unloads every passenger from one owned transporter.
    /// </summary>
    /// <param name="transporterId">The owned loaded transporter.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult UnloadTransport(Guid transporterId) =>
        TrySubmit(sequence => GameCommand.UnloadTransport(PlayerId, sequence, transporterId));

    /// <summary>
    /// Unloads every passenger from several owned transporters as one action.
    /// </summary>
    /// <param name="transporterIds">The owned loaded transporters.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult UnloadTransportGroup(IEnumerable<Guid> transporterIds)
    {
        ArgumentNullException.ThrowIfNull(transporterIds);
        return TrySubmitGroup(transporterIds.Distinct().Select(transporterId =>
            (transporterId, (Func<uint, GameCommand>)(sequence => GameCommand.UnloadTransport(
                PlayerId,
                sequence,
                transporterId)))));
    }

    /// <summary>
    /// Stops one owned mobile unit where it stands.
    /// </summary>
    /// <param name="unitId">The owned mobile unit.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult Stop(Guid unitId) =>
        TrySubmit(sequence => GameCommand.StopMovement(PlayerId, sequence, unitId));

    /// <summary>
    /// Transforms one owned mobile headquarters at its current position.
    /// </summary>
    /// <param name="vehicleId">The owned mobile headquarters.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult DeployHeadquarters(Guid vehicleId) =>
        TrySubmit(sequence => GameCommand.DeployHeadquarters(PlayerId, sequence, vehicleId));

    /// <summary>
    /// Sends one owned mobile oil extractor to an oil source and deploys it there.
    /// </summary>
    /// <param name="vehicleId">The owned mobile oil extractor.</param>
    /// <param name="oilPatchId">The selected oil source.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult DeployOilExtractor(Guid vehicleId, Guid oilPatchId) =>
        TrySubmit(sequence => GameCommand.DeployOilExtractor(
            PlayerId,
            sequence,
            vehicleId,
            oilPatchId));

    /// <summary>
    /// Queues one product that does not need a placement position.
    /// </summary>
    /// <param name="producerId">The owned producing building.</param>
    /// <param name="productDefinitionId">The requested production definition.</param>
    /// <param name="quantity">The number of copies to queue.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult Produce(Guid producerId, int productDefinitionId, int quantity = 1) =>
        TrySubmit(sequence => GameCommand.StartProduct(
            PlayerId,
            sequence,
            producerId,
            productDefinitionId,
            quantity));

    /// <summary>
    /// Removes one queued copy of a regular product from an owned producer.
    /// </summary>
    /// <param name="producerId">The owned producing building.</param>
    /// <param name="productDefinitionId">The queued product definition.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult DecreaseProductQuantity(Guid producerId, int productDefinitionId) =>
        TrySubmit(sequence => GameCommand.DecreaseProductQuantity(
            PlayerId,
            sequence,
            producerId,
            productDefinitionId));

    /// <summary>
    /// Saves one modular-vehicle design in an owned factory slot.
    /// </summary>
    /// <param name="factoryId">The owned vehicle factory.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    /// <param name="configuration">The prototype design to save.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult SavePrototypeDesign(
        Guid factoryId,
        int designSlot,
        PrototypeConfiguration configuration) =>
        TrySubmit(sequence => GameCommand.SavePrototypeDesign(
            PlayerId,
            sequence,
            factoryId,
            designSlot,
            configuration.ToConfigurationWord()));

    /// <summary>
    /// Queues copies of one modular-vehicle design saved in an owned factory slot.
    /// </summary>
    /// <param name="factoryId">The owned vehicle factory.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    /// <param name="quantity">The number of copies to queue.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult StartPrototypeProduct(
        Guid factoryId,
        int designSlot,
        int quantity = 1) =>
        TrySubmit(sequence => GameCommand.StartPrototypeProduct(
            PlayerId,
            sequence,
            factoryId,
            designSlot,
            quantity));

    /// <summary>
    /// Removes one queued copy of a modular vehicle from an owned factory.
    /// </summary>
    /// <param name="factoryId">The owned vehicle factory.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult DecreasePrototypeQuantity(Guid factoryId, int designSlot) =>
        TrySubmit(sequence => GameCommand.DecreasePrototypeQuantity(
            PlayerId,
            sequence,
            factoryId,
            designSlot));

    /// <summary>
    /// Starts construction of one building at a concrete position.
    /// </summary>
    /// <param name="producerId">The owned producing building.</param>
    /// <param name="productDefinitionId">The requested building production definition.</param>
    /// <param name="position">The requested construction position in world pixels.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult Build(
        Guid producerId,
        int productDefinitionId,
        FixedVector2 position) =>
        TrySubmit(sequence => GameCommand.StartProduct(
            PlayerId,
            sequence,
            producerId,
            productDefinitionId,
            quantity: 1,
            position,
            GameCommand.CreateConstructionSiteId(PlayerId, sequence)));

    /// <summary>
    /// Sets where the finished units of one owned producing building gather.
    /// </summary>
    /// <param name="producerId">The owned building that produces mobile units.</param>
    /// <param name="rallyPoint">The gathering point in world pixels.</param>
    /// <returns>The structured submission result.</returns>
    /// <remarks>
    /// One accepted gathering point walks every later unit out of the factory by itself, which is
    /// what keeps a computer player from spending one command of its budget per finished unit.
    /// </remarks>
    public AiCommandResult SetRallyPoint(Guid producerId, FixedVector2 rallyPoint) =>
        TrySubmit(sequence => GameCommand.SetProducerRallyPoint(
            PlayerId,
            sequence,
            producerId,
            rallyPoint,
            isSet: true));

    /// <summary>
    /// Clears the gathering point of one owned producing building.
    /// </summary>
    /// <param name="producerId">The owned building that produces mobile units.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult ClearRallyPoint(Guid producerId) =>
        TrySubmit(sequence => GameCommand.SetProducerRallyPoint(
            PlayerId,
            sequence,
            producerId,
            FixedVector2.Zero,
            isSet: false));

    /// <summary>
    /// Starts one building upgrade through an owned research building.
    /// </summary>
    /// <param name="researchBuildingId">The owned operational research building.</param>
    /// <param name="targetBuildingId">The owned upgradeable building.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult StartUpgrade(Guid researchBuildingId, Guid targetBuildingId) =>
        TrySubmit(sequence => GameCommand.StartBuildingUpgrade(
            PlayerId,
            sequence,
            researchBuildingId,
            targetBuildingId));

    /// <summary>
    /// Pauses one active building-upgrade order owned by this player.
    /// </summary>
    /// <param name="orderId">The active building-upgrade order.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult PauseUpgrade(Guid orderId) =>
        TrySubmit(sequence => GameCommand.PauseBuildingUpgrade(PlayerId, sequence, orderId));

    /// <summary>
    /// Directs one owned oil tanker to a compatible owned structure.
    /// </summary>
    /// <param name="tankerId">The owned oil tanker.</param>
    /// <param name="targetBuildingId">The owned oil extractor or power station.</param>
    /// <param name="explicitRoute">Whether route replacement remains under caller control.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult AssignTanker(Guid tankerId, Guid targetBuildingId, bool explicitRoute = false) =>
        TrySubmit(sequence => GameCommand.AssignTankerTarget(
            PlayerId,
            sequence,
            tankerId,
            targetBuildingId, explicitRoute));

    /// <summary>
    /// Directs several owned oil tankers to the same compatible owned structure as one action.
    /// </summary>
    /// <param name="tankerIds">The owned oil tankers.</param>
    /// <param name="targetBuildingId">The owned oil extractor or power station.</param>
    /// <returns>The structured result for every requested identifier.</returns>
    public AiGroupCommandResult AssignTankerGroup(
        IEnumerable<Guid> tankerIds,
        Guid targetBuildingId)
    {
        ArgumentNullException.ThrowIfNull(tankerIds);
        return TrySubmitGroup(tankerIds.Distinct().Select(tankerId =>
            (tankerId, (Func<uint, GameCommand>)(sequence => GameCommand.AssignTankerTarget(
                PlayerId,
                sequence,
                tankerId,
                targetBuildingId)))));
    }

    /// <summary>
    /// Starts reverse construction of one owned operational structure.
    /// </summary>
    /// <param name="structureId">The owned operational structure.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult RecycleBuilding(Guid structureId) =>
        TrySubmit(sequence => GameCommand.RecycleBuilding(PlayerId, sequence, structureId));

    /// <summary>
    /// Declares an alliance with another player, which answers that player's offer or makes one.
    /// </summary>
    /// <param name="otherPlayerId">The addressed participant.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult DeclareAlliance(int otherPlayerId) =>
        TrySubmit(sequence => GameCommand.DeclareAlliance(PlayerId, sequence, otherPlayerId));

    /// <summary>
    /// Ends the alliance with another player, including any unanswered offer between both.
    /// </summary>
    /// <param name="otherPlayerId">The addressed participant.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult EndAlliance(int otherPlayerId) =>
        TrySubmit(sequence => GameCommand.EndAlliance(PlayerId, sequence, otherPlayerId));

    /// <summary>
    /// Cancels one of the issuing player's production orders.
    /// </summary>
    /// <param name="orderId">The running production order.</param>
    /// <returns>The structured submission result.</returns>
    public AiCommandResult CancelOrder(Guid orderId) =>
        TrySubmit(sequence => GameCommand.CancelProduction(PlayerId, sequence, orderId));

    /// <summary>
    /// Stamps, validates, and submits the commands of one group order against one budget unit.
    /// </summary>
    /// <remarks>
    /// A group order is one player action, so it costs one budget unit however many units it
    /// covers. The budget is checked once before the batch and charged once afterwards, and only
    /// when at least one command was accepted — an order the simulation rejects outright costs a
    /// computer player nothing, exactly as a misclick costs a human nothing.
    /// </remarks>
    /// <param name="commandCandidates">The entity IDs and deferred commands in request order.</param>
    /// <returns>The structured group submission result.</returns>
    private AiGroupCommandResult TrySubmitGroup(
        IEnumerable<(Guid EntityId, Func<uint, GameCommand> CreateCommand)> commandCandidates)
    {
        _decisionScope.EnsureActive();
        (Guid EntityId, Func<uint, GameCommand> CreateCommand)[] candidates =
            commandCandidates.ToArray();
        if (_remainingBudget <= 0)
        {
            BudgetExhaustedCommandCount += candidates.Length;
            return new AiGroupCommandResult(
                AiCommandStatus.BudgetExhausted,
                candidates.Select(candidate => new AiGroupCommandItemResult(
                    candidate.EntityId,
                    sequence: null,
                    AiCommandStatus.BudgetExhausted)));
        }

        var results = new List<AiGroupCommandItemResult>();
        foreach ((Guid entityId, Func<uint, GameCommand> createCommand) in candidates)
        {
            uint sequence = _sequences.Next(PlayerId);
            GameCommand command = createCommand(sequence);
            AiCommandStatus status = !_state.IsCommandValid(command)
                ? AiCommandStatus.RejectedByGameRules
                : _submit(command)
                    ? AiCommandStatus.Accepted
                    : AiCommandStatus.RejectedByCommandSink;
            results.Add(new AiGroupCommandItemResult(entityId, sequence, status));
        }

        int acceptedCount = results.Count(result => result.Accepted);
        AcceptedCommandCount += acceptedCount;
        RejectedCommandCount += results.Count - acceptedCount;
        if (acceptedCount > 0)
        {
            _remainingBudget--;
        }

        return CreateGroupResult(results);
    }

    /// <summary>
    /// Resolves the living mobile entities behind a set of requested identifiers.
    /// </summary>
    /// <remarks>
    /// Ownership is deliberately not filtered here. The command validation rejects a foreign unit
    /// anyway, and reporting that rejection per identifier tells a computer player more than
    /// silently dropping it would.
    /// </remarks>
    /// <param name="unitIds">The requested identifiers.</param>
    /// <returns>The resolved entities, which may be fewer than requested.</returns>
    private MobileEntity[] ResolveUnits(IReadOnlyCollection<Guid> unitIds)
    {
        _decisionScope.EnsureActive();
        HashSet<Guid> selectedIds = unitIds.ToHashSet();
        return _state.Map.Entities
            .OfType<MobileEntity>()
            .Where(unit => selectedIds.Contains(unit.Id))
            .ToArray();
    }

    /// <summary>
    /// Reports one outcome per requested identifier, including those no command was formed for.
    /// </summary>
    /// <remarks>
    /// A caller passes identifiers rather than entities, so an identifier that resolves to
    /// nothing has to come back as a rejection instead of disappearing from the result. Without
    /// that, a computer player cannot tell a unit it lost from one it never named.
    /// </remarks>
    /// <param name="requestedIds">The identifiers the caller asked for, in request order.</param>
    /// <param name="submitted">The outcomes of the commands that were actually formed.</param>
    /// <returns>The completed group result.</returns>
    private static AiGroupCommandResult CompleteGroupResult(
        IReadOnlyList<Guid> requestedIds,
        AiGroupCommandResult submitted)
    {
        if (submitted.Status == AiCommandStatus.BudgetExhausted)
        {
            return new AiGroupCommandResult(
                AiCommandStatus.BudgetExhausted,
                requestedIds.Select(entityId => new AiGroupCommandItemResult(
                    entityId,
                    sequence: null,
                    AiCommandStatus.BudgetExhausted)));
        }

        IReadOnlyDictionary<Guid, AiGroupCommandItemResult> submittedByEntity = submitted.Items
            .ToDictionary(item => item.EntityId);
        return CreateGroupResult(requestedIds.Select(entityId =>
            submittedByEntity.TryGetValue(entityId, out AiGroupCommandItemResult item)
                ? item
                : new AiGroupCommandItemResult(
                    entityId,
                    sequence: null,
                    AiCommandStatus.RejectedByGameRules)));
    }

    /// <summary>Creates the aggregate status of one completed group submission.</summary>
    /// <param name="items">The member outcomes in deterministic request order.</param>
    /// <returns>The immutable group result.</returns>
    private static AiGroupCommandResult CreateGroupResult(
        IEnumerable<AiGroupCommandItemResult> items)
    {
        AiGroupCommandItemResult[] results = items.ToArray();
        int acceptedCount = results.Count(result => result.Accepted);
        AiCommandStatus aggregateStatus = results.Length == 0
            ? AiCommandStatus.NoCommands
            : acceptedCount == results.Length
                ? AiCommandStatus.Accepted
                : acceptedCount > 0
                    ? AiCommandStatus.PartiallyAccepted
                    : results.All(result =>
                        result.Status == AiCommandStatus.BudgetExhausted)
                        ? AiCommandStatus.BudgetExhausted
                    : results.Any(result =>
                        result.Status == AiCommandStatus.RejectedByCommandSink)
                        ? AiCommandStatus.RejectedByCommandSink
                        : AiCommandStatus.RejectedByGameRules;
        return new AiGroupCommandResult(aggregateStatus, results);
    }

    /// <summary>
    /// Validates, sequences, and submits one command against the remaining budget.
    /// </summary>
    /// <param name="createCommand">Builds the command from its assigned sequence number.</param>
    /// <returns>The structured submission result.</returns>
    private AiCommandResult TrySubmit(Func<uint, GameCommand> createCommand)
    {
        _decisionScope.EnsureActive();
        if (_remainingBudget <= 0)
        {
            BudgetExhaustedCommandCount++;
            return new AiCommandResult(AiCommandStatus.BudgetExhausted, null);
        }

        uint sequence = _sequences.Next(PlayerId);
        GameCommand command = createCommand(sequence);
        if (!_state.IsCommandValid(command))
        {
            RejectedCommandCount++;
            return new AiCommandResult(AiCommandStatus.RejectedByGameRules, sequence);
        }

        if (!_submit(command))
        {
            RejectedCommandCount++;
            return new AiCommandResult(AiCommandStatus.RejectedByCommandSink, sequence);
        }

        _remainingBudget--;
        AcceptedCommandCount++;
        return new AiCommandResult(AiCommandStatus.Accepted, sequence);
    }
}
