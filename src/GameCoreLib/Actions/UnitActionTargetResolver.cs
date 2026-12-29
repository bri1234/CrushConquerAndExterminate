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
using GameCoreLib.Combat;
using GameCoreLib.Economy;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;

namespace GameCoreLib.Actions;

/// <summary>
/// Resolves entity-targeted actions available to selected owned units and defensive towers.
/// </summary>
public static class UnitActionTargetResolver
{
    /// <summary>
    /// Resolves the action supported by at least one selected unit for one entity target.
    /// </summary>
    /// <param name="selectedUnits">The currently selected entities.</param>
    /// <param name="localPlayerId">The player issuing the prospective action.</param>
    /// <param name="target">The entity below the pointer.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <param name="map">
    /// The current map, needed to count the passengers of a transporter. Without it the
    /// boarding action is not offered.
    /// </param>
    /// <returns>The prepared action, or <see langword="null"/> when the target is invalid.</returns>
    public static UnitActionTarget? Resolve(
        IEnumerable<GameEntity> selectedUnits,
        int localPlayerId,
        GameEntity target,
        MultiplayerMatchState? match = null,
        GameMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(selectedUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(localPlayerId);
        ArgumentNullException.ThrowIfNull(target);

        DamageableEntity[] ownedActors = selectedUnits
            .OfType<DamageableEntity>()
            .Where(unit => unit.OwnerId == localPlayerId && !unit.IsDestroyed)
            .ToArray();
        if (ownedActors.Length == 0)
        {
            return null;
        }

        if (IsEnemyDamageableTarget(target, localPlayerId, match))
        {
            return Create(
                UnitActionKind.Attack,
                target,
                ownedActors.Where(unit => CanAttack(unit) && CombatArmamentResolver.CanEngage(unit, target)));
        }

        MobileEntity[] ownedUnits = ownedActors.OfType<MobileEntity>().ToArray();
        if (target is TechBunker bunker)
        {
            return Create(UnitActionKind.RepairBuilding, target,
                ownedUnits.Where(unit => TechBunkerPolicy.CanEnter(unit, bunker, localPlayerId)));
        }

        if (target is OilPatch { IsOccupied: false })
        {
            return Create(
                UnitActionKind.DeployOilExtractor,
                target,
                ownedUnits.Where(CanDeployOilExtractor));
        }

        if (target is Building building &&
            building.OwnerId == localPlayerId &&
            building.State == StructureState.Operational &&
            !building.IsDestroyed)
        {
            UnitActionTarget? tankerAction = Create(
                UnitActionKind.AssignTankerTarget,
                target,
                ownedUnits.OfType<Vehicle>().Where(tanker =>
                    tanker.IsTanker && TankerTargetPolicy.IsCompatible(tanker, building)));
            if (tankerAction is not null)
            {
                return tankerAction;
            }
        }

        if (target is Building repairBay &&
            RepairBayPolicy.IsUsable(repairBay, localPlayerId))
        {
            UnitActionTarget? repairBayAction = Create(
                UnitActionKind.RepairVehicle,
                target,
                ownedUnits.Where(unit => RepairBayPolicy.CanBeRepaired(unit, localPlayerId)));
            if (repairBayAction is not null)
            {
                return repairBayAction;
            }
        }

        if (target is StructureEntity repairTarget &&
            BuildingRepairPolicy.CanRepair(repairTarget, localPlayerId))
        {
            return Create(
                UnitActionKind.RepairBuilding,
                target,
                ownedUnits.Where(unit => BuildingRepairPolicy.CanRepair(unit, localPlayerId)));
        }

        // A transport prototype takes precedence over the repair arm: pointing a selection at a
        // transporter means loading it, and a transporter that is full is no repair target
        // either, so nothing is lost when the boarding action finds no taker.
        if (map is not null &&
            target is MobileEntity carrier &&
            carrier.OwnerId == localPlayerId &&
            TransportSystem.GetCapacity(carrier) > 0)
        {
            UnitActionTarget? boarding = Create(
                UnitActionKind.EnterTransport,
                target,
                ownedUnits.Where(unit => TransportSystem.CanCarry(map, carrier, unit)));
            if (boarding is not null)
            {
                return boarding;
            }
        }

        // A repair prototype comes last so that it never takes a target away from the
        // technician or the repair bay, which both have their own approach.
        if (PrototypeRepairSystem.CanBeRepaired(target, localPlayerId))
        {
            return Create(
                UnitActionKind.RepairUnit,
                target,
                ownedUnits.Where(unit =>
                    unit.Id != target.Id && PrototypeRepairSystem.IsRepairer(unit)));
        }

        return null;
    }

    /// <summary>
    /// Resolves an explicitly forced attack against an otherwise friendly target.
    /// </summary>
    /// <param name="selectedUnits">The currently selected entities.</param>
    /// <param name="localPlayerId">The player issuing the prospective action.</param>
    /// <param name="target">The entity below the pointer.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <returns>The prepared attack, or <see langword="null"/> when the target is invalid.</returns>
    /// <remarks>
    /// Own targets and allied mobile units can be attacked. Structures belonging to another
    /// allied player remain protected. A selected unit is never ordered to attack itself.
    /// </remarks>
    public static UnitActionTarget? ResolveForcedAttack(
        IEnumerable<GameEntity> selectedUnits,
        int localPlayerId,
        GameEntity target,
        MultiplayerMatchState? match = null)
    {
        ArgumentNullException.ThrowIfNull(selectedUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(localPlayerId);
        ArgumentNullException.ThrowIfNull(target);

        if (!IsForcedAttackTarget(target, localPlayerId, match))
        {
            return null;
        }

        return Create(
            UnitActionKind.Attack,
            target,
            selectedUnits.OfType<DamageableEntity>().Where(unit =>
                unit.OwnerId == localPlayerId &&
                !unit.IsDestroyed &&
                unit.Id != target.Id &&
                CanAttack(unit) && CombatArmamentResolver.CanEngage(unit, target)));
    }

    /// <summary>
    /// Resolves an explicitly forced attack on one point of the map.
    /// </summary>
    /// <param name="selectedUnits">The currently selected entities.</param>
    /// <param name="localPlayerId">The player issuing the prospective action.</param>
    /// <param name="position">The point below the pointer.</param>
    /// <returns>The prepared attack, or <see langword="null"/> without an armed unit.</returns>
    /// <remarks>
    /// Nothing has to stand on the point. The units fire at it until they are given another
    /// order; whoever walks into a blast takes the damage, and an oil source there catches fire.
    /// </remarks>
    public static UnitActionTarget? ResolveGroundAttack(
        IEnumerable<GameEntity> selectedUnits,
        int localPlayerId,
        FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(selectedUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(localPlayerId);

        Guid[] actorIds = selectedUnits
            .OfType<DamageableEntity>()
            .Where(unit =>
                unit.OwnerId == localPlayerId &&
                !unit.IsDestroyed &&
                CanAttack(unit))
            .Select(unit => unit.Id)
            .ToArray();
        return actorIds.Length == 0
            ? null
            : new UnitActionTarget(UnitActionKind.Attack, Guid.Empty, actorIds, position);
    }

    /// <summary>
    /// Gets whether an entity is a living enemy mobile unit or structure.
    /// </summary>
    /// <param name="target">The prospective target.</param>
    /// <param name="localPlayerId">The local player's identifier.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <returns>Whether the target can be attacked.</returns>
    private static bool IsEnemyDamageableTarget(
        GameEntity target,
        int localPlayerId,
        MultiplayerMatchState? match) =>
        target is MobileEntity or StructureEntity &&
        target is DamageableEntity { IsDestroyed: false } &&
        target.OwnerId > 0 &&
        !(match?.AreAllied(target.OwnerId, localPlayerId) ?? target.OwnerId == localPlayerId);

    /// <summary>
    /// Gets whether an entity may receive an explicitly forced attack.
    /// </summary>
    /// <param name="target">The prospective target.</param>
    /// <param name="localPlayerId">The local player's identifier.</param>
    /// <param name="match">The optional current team relationships.</param>
    /// <returns>Whether the target may receive the forced attack.</returns>
    private static bool IsForcedAttackTarget(
        GameEntity target,
        int localPlayerId,
        MultiplayerMatchState? match)
    {
        if (target.OwnerId <= 0 || !AttackEvaluator.IsAttackable(target, out _))
        {
            return false;
        }

        bool isAllied = match?.AreAllied(target.OwnerId, localPlayerId) ??
            target.OwnerId == localPlayerId;
        return !isAllied || target.OwnerId == localPlayerId || target is MobileEntity;
    }

    /// <summary>
    /// Gets whether a mobile unit or operational tower has a combat attack.
    /// </summary>
    /// <param name="unit">The prospective actor.</param>
    /// <returns>Whether the unit can attack.</returns>
    /// <remarks>
    /// A modular vehicle answers this from its mounted assembly, so the attack cursor appears
    /// over an armed prototype and stays away from a transporter or a repair vehicle.
    /// </remarks>
    private static bool CanAttack(GameEntity unit) =>
        unit is MobileEntity or Tower { State: StructureState.Operational } &&
        CombatLoadoutResolver.TryResolve(unit, out CombatDefinition? definition) &&
        definition.IsArmed &&
        definition.HasUsableRange;

    /// <summary>
    /// Gets whether a mobile unit can deploy an oil extractor.
    /// </summary>
    /// <param name="unit">The prospective actor.</param>
    /// <returns>Whether the unit deploys a building that requires oil.</returns>
    private static bool CanDeployOilExtractor(MobileEntity unit) =>
        unit is Vehicle &&
        BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
            unit.DefinitionId,
            out BuildingDefinition? definition) &&
        definition.RequiresOilPatch &&
        definition.DeploymentVehicleSpriteId == unit.SpriteId;

    /// <summary>
    /// Creates an action only when at least one selected unit is eligible.
    /// </summary>
    /// <param name="kind">The resolved action.</param>
    /// <param name="target">The target entity.</param>
    /// <param name="actors">The eligible selected units.</param>
    /// <returns>The action target, or <see langword="null"/> without eligible actors.</returns>
    private static UnitActionTarget? Create(
        UnitActionKind kind,
        GameEntity target,
        IEnumerable<GameEntity> actors)
    {
        Guid[] actorIds = actors.Select(actor => actor.Id).ToArray();
        return actorIds.Length == 0
            ? null
            : new UnitActionTarget(kind, target.Id, actorIds);
    }
}
