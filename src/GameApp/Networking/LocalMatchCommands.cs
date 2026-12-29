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
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameApp.Networking;

/// <summary>Creates local commands and owns their sequence across facade handles and recovered states.</summary>
internal sealed class LocalMatchCommands
{
    private readonly Func<LockstepGameState?> _getState;
    private readonly Action<GameCommand> _submit;
    private uint _localCommandSequence;

    /// <summary>Gets the current state, including replacements received during recovery.</summary>
    private LockstepGameState? State => _getState();

    /// <summary>Connects command creation to the current match state and its role-specific submission path.</summary>
    internal LocalMatchCommands(Func<LockstepGameState?> getState, Action<GameCommand> submit)
    {
        _getState = getState;
        _submit = submit;
    }

    /// <summary>Starts a new match's sequence; recovery deliberately does not reset it.</summary>
    internal void Reset() => _localCommandSequence = 0;

    /// <summary>Gets the sequence the local player's next command takes, without consuming it.</summary>
    /// <remarks>
    /// It continues after the highest sequence the state has applied for the player, so that a resumed match does not
    /// repeat the identifiers its first orders and construction sites took from their sequences.
    /// </remarks>
    /// <param name="localPlayerId">The local player.</param>
    /// <returns>The next sequence.</returns>
    private uint PeekNextSequence(int localPlayerId)
    {
        uint applied = State?.Match.Players.TryGetValue(localPlayerId, out MultiplayerPlayerState? player) == true
            ? player.LastCommandSequence
            : 0;
        return checked(Math.Max(_localCommandSequence, applied) + 1);
    }

    /// <summary>Consumes the sequence of the local player's next command.</summary>
    /// <param name="localPlayerId">The local player.</param>
    /// <returns>The sequence.</returns>
    private uint NextSequence(int localPlayerId) => _localCommandSequence = PeekNextSequence(localPlayerId);

    /// <summary>
    /// Submits unit production or direct building placement for the local player.
    /// </summary>
    internal void SubmitProduct(
        int localPlayerId,
        Guid producerEntityId,
        int productDefinitionId,
        FixedVector2? placementPosition)
    {
        if (State is null)
        {
            return;
        }

        ProductionDefinition product = ProductionDefinitionCatalog.Get(productDefinitionId);
        uint sequence = NextSequence(localPlayerId);
        Guid? constructionSiteId = product.RequiresPlacement
            ? GameCommand.CreateConstructionSiteId(localPlayerId, sequence)
            : null;
        GameCommand command = GameCommand.StartProduct(
            localPlayerId,
            sequence,
            producerEntityId,
            productDefinitionId,
            quantity: 1,
            placementPosition,
            constructionSiteId);
        _submit(command);
    }

    /// <summary>
    /// Submits continuous production of one unit product for the local player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The unit product definition identifier.</param>
    internal void SubmitContinuousProduct(
        int localPlayerId,
        Guid producerEntityId,
        int productDefinitionId)
    {
        if (State is null)
        {
            return;
        }

        _submit(GameCommand.StartProduct(
            localPlayerId,
            NextSequence(localPlayerId),
            producerEntityId,
            productDefinitionId,
            quantity: ProductionSystem.ContinuousProductionCount));
    }

    /// <summary>
    /// Submits continuous production of a saved prototype design for the local player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    internal void SubmitContinuousPrototypeProduct(
        int localPlayerId,
        Guid factoryEntityId,
        int designSlot)
    {
        if (State is null)
        {
            return;
        }

        _submit(GameCommand.StartPrototypeProduct(
            localPlayerId,
            NextSequence(localPlayerId),
            factoryEntityId,
            designSlot,
            quantity: ProductionSystem.ContinuousProductionCount));
    }

    /// <summary>
    /// Submits the immediate cancellation of a whole production order of the local player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="orderId">The order to cancel.</param>
    internal void SubmitProductionCancel(int localPlayerId, Guid orderId)
    {
        if (State is null)
        {
            return;
        }

        _submit(GameCommand.CancelProduction(localPlayerId, NextSequence(localPlayerId), orderId));
    }

    /// <summary>
    /// Submits one immediate unit deployment for a debug-enabled match.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="producerEntityId">The owned building used as spawn source.</param>
    /// <param name="productDefinitionId">The modifier-selected mobile unit.</param>
    internal void SubmitDebugUnit(
        int localPlayerId,
        Guid producerEntityId,
        int productDefinitionId)
    {
        if (State?.DebugMode != true)
        {
            return;
        }

        uint sequence = NextSequence(localPlayerId);
        _submit(GameCommand.DebugSpawnUnit(
            localPlayerId,
            sequence,
            producerEntityId,
            productDefinitionId));
    }

    /// <summary>
    /// Submits one declaration of an alliance with another player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="otherPlayerId">The addressed player.</param>
    internal void SubmitAllianceDeclaration(int localPlayerId, int otherPlayerId) =>
        _submit(GameCommand.DeclareAlliance(localPlayerId, NextSequence(localPlayerId), otherPlayerId));

    /// <summary>
    /// Submits the end of the alliance with another player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="otherPlayerId">The addressed player.</param>
    internal void SubmitAllianceEnd(int localPlayerId, int otherPlayerId) =>
        _submit(GameCommand.EndAlliance(localPlayerId, NextSequence(localPlayerId), otherPlayerId));

    /// <summary>
    /// Submits an immediate upgrade of all local-player buildings for a debug-enabled match.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    internal void SubmitDebugBuildingUpgrades(int localPlayerId)
    {
        if (State?.DebugMode != true)
        {
            return;
        }

        uint sequence = NextSequence(localPlayerId);
        _submit(GameCommand.DebugUpgradeAllBuildings(localPlayerId, sequence));
    }

    /// <summary>
    /// Submits one queue decrease for a unit product of the local player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product.</param>
    internal void SubmitProductQuantityDecrease(
        int localPlayerId,
        Guid producerEntityId,
        int productDefinitionId)
    {
        if (State is null)
        {
            return;
        }

        uint sequence = NextSequence(localPlayerId);
        _submit(GameCommand.DecreaseProductQuantity(
            localPlayerId,
            sequence,
            producerEntityId,
            productDefinitionId));
    }

    /// <summary>
    /// Submits one prototype design save for the local player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    /// <param name="configurationWord">The condensed design to save.</param>
    internal void SubmitPrototypeDesign(
        int localPlayerId,
        Guid factoryEntityId,
        int designSlot,
        int configurationWord)
    {
        if (State is null)
        {
            return;
        }

        _submit(GameCommand.SavePrototypeDesign(
            localPlayerId,
            NextSequence(localPlayerId),
            factoryEntityId,
            designSlot,
            configurationWord));
    }

    /// <summary>
    /// Submits one prototype production order for the local player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    internal void SubmitPrototypeProduct(int localPlayerId, Guid factoryEntityId, int designSlot)
    {
        if (State is null)
        {
            return;
        }

        _submit(GameCommand.StartPrototypeProduct(
            localPlayerId,
            NextSequence(localPlayerId),
            factoryEntityId,
            designSlot));
    }

    /// <summary>
    /// Submits one queue decrease for a prototype design of the local player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    internal void SubmitPrototypeQuantityDecrease(
        int localPlayerId,
        Guid factoryEntityId,
        int designSlot)
    {
        if (State is null)
        {
            return;
        }

        _submit(GameCommand.DecreasePrototypeQuantity(
            localPlayerId,
            NextSequence(localPlayerId),
            factoryEntityId,
            designSlot));
    }

    /// <summary>
    /// Submits one deterministic move command for every formation target.
    /// </summary>
    internal void SubmitMoves(int localPlayerId, IEnumerable<UnitMoveTarget> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        if (State is null)
        {
            return;
        }

        UnitMoveTarget[] moveTargets = targets.ToArray();
        uint movementGroupId = moveTargets.Length >= FlowFieldGroupCatalog.MinimumUnitCount
            ? PeekNextSequence(localPlayerId)
            : 0;
        foreach (UnitMoveTarget target in moveTargets)
        {
            uint sequence = NextSequence(localPlayerId);
            _submit(new GameCommand(
                localPlayerId,
                sequence,
                target.UnitId,
                target.Destination,
                movementGroupId));
        }
    }

    /// <summary>
    /// Submits one deterministic gathering-point change for an owned producing building.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="buildingId">The owned building whose finished units gather.</param>
    /// <param name="rallyPoint">The gathering point, ignored when clearing.</param>
    /// <param name="isSet">Whether a gathering point is set rather than cleared.</param>
    internal void SubmitProducerRallyPoint(
        int localPlayerId,
        Guid buildingId,
        FixedVector2 rallyPoint,
        bool isSet)
    {
        if (State is null)
        {
            return;
        }

        _submit(GameCommand.SetProducerRallyPoint(
            localPlayerId,
            NextSequence(localPlayerId),
            buildingId,
            rallyPoint,
            isSet));
    }

    /// <summary>
    /// Submits one stop command for each selected mobile unit or tower in identifier order.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the commands.</param>
    /// <param name="unitIds">The selected mobile unit and tower identifiers.</param>
    internal void SubmitMovementStops(int localPlayerId, IEnumerable<Guid> unitIds)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        if (State is null)
        {
            return;
        }

        foreach (Guid unitId in unitIds.Order())
        {
            uint sequence = NextSequence(localPlayerId);
            _submit(GameCommand.StopMovement(localPlayerId, sequence, unitId));
        }
    }

    /// <summary>
    /// Submits one deterministic transformation command for an owned mobile headquarters.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="vehicleId">The mobile headquarters to transform.</param>
    internal void SubmitHeadquartersDeployment(int localPlayerId, Guid vehicleId)
    {
        if (State is null)
        {
            return;
        }

        uint sequence = NextSequence(localPlayerId);
        _submit(GameCommand.DeployHeadquarters(
            localPlayerId,
            sequence,
            vehicleId));
    }

    /// <summary>
    /// Submits one deterministic recycling command for an owned operational building.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="structureId">The building to recycle.</param>
    internal void SubmitBuildingRecycling(int localPlayerId, Guid structureId)
    {
        if (State is null)
        {
            return;
        }

        uint sequence = NextSequence(localPlayerId);
        _submit(GameCommand.RecycleBuilding(
            localPlayerId,
            sequence,
            structureId));
    }

    /// <summary>
    /// Submits a building-upgrade start or resume command for the local player.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="researchBuildingId">The selected research building.</param>
    /// <param name="targetBuildingId">The building to upgrade.</param>
    internal void SubmitBuildingUpgrade(
        int localPlayerId,
        Guid researchBuildingId,
        Guid targetBuildingId)
    {
        if (State is null)
        {
            return;
        }

        uint sequence = NextSequence(localPlayerId);
        _submit(GameCommand.StartBuildingUpgrade(
            localPlayerId,
            sequence,
            researchBuildingId,
            targetBuildingId));
    }

    /// <summary>
    /// Submits a pause command for the local player's active building upgrade.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the command.</param>
    /// <param name="orderId">The active building-upgrade order.</param>
    internal void SubmitBuildingUpgradePause(int localPlayerId, Guid orderId)
    {
        if (State is null)
        {
            return;
        }

        uint sequence = NextSequence(localPlayerId);
        _submit(GameCommand.PauseBuildingUpgrade(localPlayerId, sequence, orderId));
    }

    /// <summary>
    /// Submits every supported command represented by a prepared selected-unit action.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the action.</param>
    /// <param name="action">The validated action target and eligible actors.</param>
    internal void SubmitUnitAction(int localPlayerId, UnitActionTarget action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (State is null)
        {
            return;
        }

        foreach (Guid actorId in action.ActorIds)
        {
            GameCommand? command = UnitActionCommandFactory.Create(
                localPlayerId,
                NextSequence(localPlayerId),
                actorId,
                action);
            if (command is GameCommand order && State.IsCommandValid(order))
            {
                _submit(order);
            }
        }
    }

    /// <summary>
    /// Adds one stop to the end of the route of every named unit.
    /// </summary>
    /// <param name="localPlayerId">The player laying out the route.</param>
    /// <param name="targets">The units and the stop each of them drives to.</param>
    /// <param name="pathId">The identifier shared by the units of this route.</param>
    /// <remarks>
    /// Every unit gets its own command, so one that died on the way is dropped by the
    /// validation without taking the rest of the route order with it.
    /// </remarks>
    internal void SubmitRouteWaypoints(
        int localPlayerId,
        IEnumerable<UnitMoveTarget> targets,
        uint pathId)
    {
        ArgumentNullException.ThrowIfNull(targets);
        if (State is null)
        {
            return;
        }

        foreach (UnitMoveTarget target in targets)
        {
            GameCommand command = GameCommand.AppendRouteWaypoint(
                localPlayerId,
                NextSequence(localPlayerId),
                target.UnitId,
                target.Destination,
                pathId);
            if (State.IsCommandValid(command))
            {
                _submit(command);
            }
        }
    }

    /// <summary>
    /// Orders every named transporter to put its passengers back on the map.
    /// </summary>
    /// <param name="localPlayerId">The player issuing the orders.</param>
    /// <param name="transporterIds">The transporters that should unload.</param>
    /// <remarks>
    /// Every transporter gets its own command, so one that is empty or no longer owned is
    /// dropped by the validation without taking the others with it.
    /// </remarks>
    internal void SubmitUnloadTransport(int localPlayerId, IEnumerable<Guid> transporterIds)
    {
        ArgumentNullException.ThrowIfNull(transporterIds);
        if (State is null)
        {
            return;
        }

        foreach (Guid transporterId in transporterIds)
        {
            GameCommand command = GameCommand.UnloadTransport(
                localPlayerId,
                NextSequence(localPlayerId),
                transporterId);
            if (State.IsCommandValid(command))
            {
                _submit(command);
            }
        }
    }
}
