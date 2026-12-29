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
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;

namespace GameApp.Networking;

/// <summary>
/// Submits match commands in the name of one player.
/// </summary>
/// <param name="match">The shared local command sequencer the commands are given to.</param>
/// <param name="playerId">The slot every command is issued under.</param>
/// <remarks>
/// The interface never names the player it acts for - it only ever acts for the local one - so
/// the slot is bound here, once, instead of being threaded through every call. A handle is only
/// handed out by a session whose match is running, which is what used to make every one of
/// these methods repeat the same phase check.
/// </remarks>
internal readonly struct MatchCommands(LocalMatchCommands match, int playerId)
{
    /// <summary>Submits unit production or a direct building placement.</summary>
    /// <param name="producerEntityId">The selected concrete production building.</param>
    /// <param name="productDefinitionId">The requested product definition identifier.</param>
    /// <param name="placementPosition">The building position, or <see langword="null"/> for units.</param>
    internal void SubmitProduct(
        Guid producerEntityId,
        int productDefinitionId,
        FixedVector2? placementPosition = null) =>
        match.SubmitProduct(playerId, producerEntityId, productDefinitionId, placementPosition);

    /// <summary>Submits continuous production of one unit product.</summary>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The unit product definition identifier.</param>
    internal void SubmitContinuousProduct(Guid producerEntityId, int productDefinitionId) =>
        match.SubmitContinuousProduct(playerId, producerEntityId, productDefinitionId);

    /// <summary>Submits continuous production of a saved prototype design.</summary>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    internal void SubmitContinuousPrototypeProduct(Guid factoryEntityId, int designSlot) =>
        match.SubmitContinuousPrototypeProduct(playerId, factoryEntityId, designSlot);

    /// <summary>Submits the immediate cancellation of a whole production order.</summary>
    /// <param name="orderId">The order to cancel.</param>
    internal void SubmitProductionCancel(Guid orderId) =>
        match.SubmitProductionCancel(playerId, orderId);

    /// <summary>Declares an alliance with another player.</summary>
    /// <param name="otherPlayerId">The addressed player.</param>
    internal void SubmitAllianceDeclaration(int otherPlayerId) =>
        match.SubmitAllianceDeclaration(playerId, otherPlayerId);

    /// <summary>Ends the alliance with another player, or takes back an unanswered offer.</summary>
    /// <param name="otherPlayerId">The addressed player.</param>
    internal void SubmitAllianceEnd(int otherPlayerId) =>
        match.SubmitAllianceEnd(playerId, otherPlayerId);

    /// <summary>Submits an immediate unit deployment in debug mode.</summary>
    /// <param name="producerEntityId">The owned building used as spawn source.</param>
    /// <param name="productDefinitionId">The modifier-selected mobile unit.</param>
    internal void SubmitDebugUnit(Guid producerEntityId, int productDefinitionId) =>
        match.SubmitDebugUnit(playerId, producerEntityId, productDefinitionId);

    /// <summary>Submits an immediate upgrade of all owned buildings in debug mode.</summary>
    internal void SubmitDebugBuildingUpgrades() => match.SubmitDebugBuildingUpgrades(playerId);

    /// <summary>Submits one queue decrease for a unit product.</summary>
    /// <param name="producerEntityId">The producing building.</param>
    /// <param name="productDefinitionId">The queued unit product definition identifier.</param>
    internal void SubmitProductQuantityDecrease(Guid producerEntityId, int productDefinitionId) =>
        match.SubmitProductQuantityDecrease(playerId, producerEntityId, productDefinitionId);

    /// <summary>Submits one prototype design save.</summary>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    /// <param name="configurationWord">The condensed design to save.</param>
    internal void SubmitPrototypeDesign(
        Guid factoryEntityId,
        int designSlot,
        int configurationWord) =>
        match.SubmitPrototypeDesign(playerId, factoryEntityId, designSlot, configurationWord);

    /// <summary>Submits one prototype production order.</summary>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    internal void SubmitPrototypeProduct(Guid factoryEntityId, int designSlot) =>
        match.SubmitPrototypeProduct(playerId, factoryEntityId, designSlot);

    /// <summary>Submits one queue decrease for a prototype design.</summary>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlot">The zero-based design slot.</param>
    internal void SubmitPrototypeQuantityDecrease(Guid factoryEntityId, int designSlot) =>
        match.SubmitPrototypeQuantityDecrease(playerId, factoryEntityId, designSlot);

    /// <summary>Submits one gathering-point change for an owned producing building.</summary>
    /// <param name="buildingId">The owned building whose finished units gather.</param>
    /// <param name="rallyPoint">The gathering point, ignored when clearing.</param>
    /// <param name="isSet">Whether a gathering point is set rather than cleared.</param>
    internal void SubmitProducerRallyPoint(Guid buildingId, FixedVector2 rallyPoint, bool isSet) =>
        match.SubmitProducerRallyPoint(playerId, buildingId, rallyPoint, isSet);

    /// <summary>Submits one move command for every assigned group destination.</summary>
    /// <param name="targets">The unit identifiers and their formation destinations.</param>
    internal void SubmitMoves(IEnumerable<UnitMoveTarget> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        match.SubmitMoves(playerId, targets);
    }

    /// <summary>Stops mobile units and cancels manual tower attacks.</summary>
    /// <param name="unitIds">The selected mobile unit and tower identifiers.</param>
    internal void SubmitMovementStops(IEnumerable<Guid> unitIds)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        match.SubmitMovementStops(playerId, unitIds);
    }

    /// <summary>Submits a transformation command for an owned mobile headquarters.</summary>
    /// <param name="vehicleId">The mobile headquarters to transform.</param>
    internal void SubmitHeadquartersDeployment(Guid vehicleId) =>
        match.SubmitHeadquartersDeployment(playerId, vehicleId);

    /// <summary>Submits a recycling command for an owned operational building.</summary>
    /// <param name="structureId">The building to recycle.</param>
    internal void SubmitBuildingRecycling(Guid structureId) =>
        match.SubmitBuildingRecycling(playerId, structureId);

    /// <summary>Submits a building-upgrade start or resume command.</summary>
    /// <param name="researchBuildingId">The selected research building.</param>
    /// <param name="targetBuildingId">The building to upgrade.</param>
    internal void SubmitBuildingUpgrade(Guid researchBuildingId, Guid targetBuildingId) =>
        match.SubmitBuildingUpgrade(playerId, researchBuildingId, targetBuildingId);

    /// <summary>Submits a pause command for the active building upgrade.</summary>
    /// <param name="orderId">The active upgrade-order identifier.</param>
    internal void SubmitBuildingUpgradePause(Guid orderId) =>
        match.SubmitBuildingUpgradePause(playerId, orderId);

    /// <summary>Submits a supported prepared entity action.</summary>
    /// <param name="action">The action target and eligible selected units.</param>
    internal void SubmitUnitAction(UnitActionTarget action)
    {
        ArgumentNullException.ThrowIfNull(action);
        match.SubmitUnitAction(playerId, action);
    }

    /// <summary>Adds one stop to the route of every named unit.</summary>
    /// <param name="targets">The units and the stop each of them drives to.</param>
    /// <param name="pathId">The identifier shared by the units of this route.</param>
    internal void SubmitRouteWaypoints(IEnumerable<UnitMoveTarget> targets, uint pathId) =>
        match.SubmitRouteWaypoints(playerId, targets, pathId);

    /// <summary>
    /// Orders every named transporter to put its passengers back on the map.
    /// </summary>
    /// <param name="transporterIds">The transporters that should unload.</param>
    internal void SubmitUnloadTransport(IEnumerable<Guid> transporterIds)
    {
        ArgumentNullException.ThrowIfNull(transporterIds);
        match.SubmitUnloadTransport(playerId, transporterIds);
    }
}
