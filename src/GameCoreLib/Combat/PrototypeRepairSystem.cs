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
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Combat;

/// <summary>
/// Lets repair drones and modular repair vehicles restore the hit points of a neighbour.
/// </summary>
public sealed class PrototypeRepairSystem
{
    /// <summary>The hit points one repair assembly restores per simulation tick.</summary>
    public const int RepairPerTick = 6;

    private readonly GameMap _map;

    /// <summary>
    /// Creates a repair pass for one map.
    /// </summary>
    /// <param name="map">The map holding the repairers and their targets.</param>
    public PrototypeRepairSystem(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Determines whether one unit carries a repair assembly.
    /// </summary>
    /// <param name="unit">The unit to inspect.</param>
    /// <returns><see langword="true"/> when the unit can repair at all.</returns>
    public static bool IsRepairer(MobileEntity unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return IsRepairer(unit.DefinitionId, unit.PrototypeConfigurationWord);
    }

    /// <summary>
    /// Determines whether one definition and modular configuration carry a repair assembly.
    /// </summary>
    /// <remarks>
    /// This is the planning counterpart of the entity overload. A computer player reading the
    /// world through immutable observations holds exactly a definition identifier and a
    /// configuration word, so the rule deciding whether <c>RepairUnit</c> is even an option has
    /// to be answerable from those two.
    /// </remarks>
    /// <param name="definitionId">The stable unit-definition identifier.</param>
    /// <param name="prototypeConfigurationWord">The modular configuration word, or zero.</param>
    /// <returns><see langword="true"/> when the combination can repair at all.</returns>
    public static bool IsRepairer(int definitionId, int prototypeConfigurationWord) =>
        definitionId == 23 || CombatLoadoutResolver.TryGetUpperAssembly(
            definitionId,
            prototypeConfigurationWord,
            out PrototypeWeaponDefinition? assembly) &&
        assembly.Role == PrototypeWeaponRole.Repair;

    /// <summary>
    /// Determines whether one entity may be sent to a repair assembly.
    /// </summary>
    /// <param name="target">The prospective target.</param>
    /// <returns><see langword="true"/> when the entity can take repairs.</returns>
    public static bool CanBeRepaired(GameEntity target, int playerId)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target is DamageableEntity { IsDestroyed: false } damageable &&
            damageable.OwnerId == playerId &&
            damageable.HitPoints < damageable.MaximumHitPoints &&
            target is not MobileEntity { IsLoaded: true } &&
            target is not Aircraft { IsAirborne: true } &&
            target is not StructureEntity { State: not Enums.StructureState.Operational };
    }

    /// <summary>
    /// Advances every ordered repair by one simulation tick.
    /// </summary>
    public void AdvanceTick()
    {
        foreach (MobileEntity repairer in _map.Entities
            .OfType<MobileEntity>()
            .Where(unit =>
                !unit.IsDestroyed && !unit.IsLoaded && !unit.IsDormant && !unit.IsLeavingProducer &&
                (unit.PendingActionKind == UnitActionKind.RepairUnit ||
                 unit.PendingActionKind is null && unit.RouteWaypoints.Count == 0 &&
                 unit.Position == unit.Destination && IsRepairer(unit)))
            .OrderBy(unit => unit.Id)
            .ToArray())
        {
            repairer.FiringTicks = 0;
            if (repairer.PendingActionKind is null)
            {
                MobileEntity? target = FindNearbyTarget(repairer);
                if (target is null)
                {
                    continue;
                }

                repairer.AssignAction(UnitActionKind.RepairUnit, target.Id, target.Position);
            }

            AdvanceRepairer(repairer);
        }
    }

    /// <summary>Choose the closest stationary patient within four tiles, breaking ties by stable ID.</summary>
    private MobileEntity? FindNearbyTarget(MobileEntity repairer)
    {
        const int radius = 4 * MapTile.WidthInPixels;
        MobileEntity? nearest = null;
        int bestDistance = radius;
        foreach (GameEntity entity in _map.Entities)
        {
            if (entity is not MobileEntity unit || unit == repairer || unit.Position != unit.Destination ||
                !CanBeRepaired(unit, repairer.OwnerId))
            {
                continue;
            }

            int distance = CombatGeometry.DistanceInPixels(repairer.Position, unit.Position);
            if (distance < bestDistance || distance == bestDistance &&
                (nearest is null || unit.Id.CompareTo(nearest.Id) < 0))
            {
                nearest = unit;
                bestDistance = distance;
            }
        }

        return nearest;
    }

    /// <summary>
    /// Advances the order of one repair vehicle.
    /// </summary>
    /// <param name="repairer">The vehicle carrying the repair order.</param>
    private void AdvanceRepairer(MobileEntity repairer)
    {
        if (repairer.TargetEntityId is not Guid targetId ||
            !_map.TryGetEntity(targetId, out GameEntity? target) ||
            !IsRepairer(repairer) ||
            !CanBeRepaired(target, repairer.OwnerId))
        {
            repairer.CancelActionAndMovement();
            return;
        }

        if (!EntityFootprint.AreAdjacent(repairer, target))
        {
            repairer.UpdateActionDestination(target.Position);
            return;
        }

        repairer.HoldPositionForAction();

        // Finish aiming the mount before applying its effect.
        if (!TurretController.TrackTarget(repairer, target.Position))
        {
            return;
        }

        // RestoreHitPoints clamps the result to the maximum.
        ((DamageableEntity)target).RestoreHitPoints(RepairPerTick);
        repairer.FiringTicks = Math.Max(repairer.FiringTicks, 1);
    }
}
