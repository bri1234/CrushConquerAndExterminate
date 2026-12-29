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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Resolves generic unit risk and blockage retry behavior shared by all pathfinders.
/// </summary>
internal static class NavigationTraversalProfileResolver
{
    private const int RetryIntervalInBlockedTicks = 10;

    /// <summary>
    /// Creates the current traversal profile for one unit.
    /// </summary>
    /// <param name="unit">The moving unit and its current retry state.</param>
    /// <param name="definition">The unit definition.</param>
    /// <returns>The deterministic traversal profile.</returns>
    internal static NavigationTraversalProfile Create(
        MobileEntity unit,
        UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(definition);
        int retryStage = unit.BlockedMovementTicks / RetryIntervalInBlockedTicks;
        NavigationMoveType maximumMoveType = retryStage switch
        {
            0 => NavigationMoveType.Free,
            1 => NavigationMoveType.MovingBlock,
            _ => NavigationMoveType.TemporaryBlock,
        };
        // TODO: Extend the maximum to Destroyable only after pathfinding can emit
        // deterministic attack actions and resume the route after the obstacle is removed.
        bool canAttack = definition.CanAttack || IsArmedPrototype(unit);
        int threatCost = definition.Kind switch
        {
            ProductionProductKind.Infantry when definition.CanRepair => 35,
            ProductionProductKind.Infantry => 25,
            ProductionProductKind.Vehicle when !canAttack => 30,
            ProductionProductKind.Vehicle => 20,
            ProductionProductKind.Aircraft => 10,
            _ => throw new InvalidOperationException(
                $"Unit definition {definition.DefinitionId} has unsupported kind {definition.Kind}."),
        };
        return new NavigationTraversalProfile(
            unit.OwnerId,
            canAttack,
            maximumMoveType,
            threatCost);
    }

    /// <summary>
    /// Determines whether a modular vehicle carries a usable weapon.
    /// </summary>
    /// <param name="unit">The moving unit.</param>
    /// <returns>Whether the mounted assembly can attack.</returns>
    /// <remarks>
    /// The chassis definitions cannot attack, because the assembly decides that. A plain transport
    /// or repair vehicle therefore keeps the careful route of an unarmed vehicle, while an armed
    /// prototype plans like any other combat vehicle.
    /// </remarks>
    private static bool IsArmedPrototype(MobileEntity unit) =>
        unit.PrototypeConfigurationWord != 0 &&
        CombatLoadoutResolver.TryResolve(unit, out CombatDefinition? combat) &&
        combat.IsArmed &&
        combat.HasUsableRange;
}
