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
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Combat;

/// <summary>
/// Selects passable firing positions around stationary attack targets.
/// </summary>
internal sealed class CombatApproachDestinationResolver
{
    private readonly GameMap _map;
    private readonly AttackEvaluator _evaluator;
    private readonly UnitNavigationMap _navigationMap;

    /// <summary>
    /// Creates one resolver over the static navigation state of the current tick.
    /// </summary>
    /// <param name="map">The map containing attackers, targets, and obstacles.</param>
    /// <param name="evaluator">The attack evaluator used to validate firing positions.</param>
    /// <param name="match">The optional current team relationships.</param>
    internal CombatApproachDestinationResolver(
        GameMap map,
        AttackEvaluator evaluator,
        Multiplayer.MultiplayerMatchState? match = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(evaluator);
        _map = map;
        _evaluator = evaluator;
        _navigationMap = new UnitNavigationMap(map, match);
    }

    /// <summary>
    /// Gets whether a destination remains a free position from which the target can be fired at.
    /// </summary>
    /// <param name="attacker">The unit approaching the target.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapons">The attacker's usable weapons.</param>
    /// <param name="target">The stationary target.</param>
    /// <param name="destination">The prospective firing position.</param>
    /// <param name="reservedCells">Cells already assigned to other attackers this tick.</param>
    /// <returns>Whether the destination can still be used.</returns>
    internal bool IsValid(
        MobileEntity attacker,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons,
        StructureEntity target,
        FixedVector2 destination,
        IReadOnlySet<Point> reservedCells)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(weapons);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(reservedCells);
        UnitDefinition unitDefinition = UnitDefinitionCatalog.Get(attacker.DefinitionId);
        Point cell = UnitNavigationGrid.GetCell(destination);
        return _navigationMap.IsCellPassable(unitDefinition, cell, reservedCells) &&
            CanFireFrom(attacker, definition, weapons, target, destination);
    }

    /// <summary>
    /// Finds the nearest unreserved passable position that can fire at the target.
    /// </summary>
    /// <param name="attacker">The unit approaching the target.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapons">The attacker's usable weapons.</param>
    /// <param name="target">The stationary target.</param>
    /// <param name="reservedCells">Cells already assigned to other attackers this tick.</param>
    /// <returns>The selected world position, or no position when none is available.</returns>
    internal FixedVector2? Resolve(
        MobileEntity attacker,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons,
        StructureEntity target,
        IReadOnlySet<Point> reservedCells)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(weapons);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(reservedCells);
        UnitDefinition unitDefinition = UnitDefinitionCatalog.Get(attacker.DefinitionId);
        Point targetCell = UnitNavigationGrid.GetCell(target.Position);
        Point attackerCell = UnitNavigationGrid.GetCell(attacker.Position);
        int maximumDistanceInPixels = checked(
            definition.MaximumRangeInPixels + AttackEvaluator.BuildingDistanceCorrection);
        int searchRadiusInTiles = checked(
            (maximumDistanceInPixels + MapTile.WidthInPixels - 1) / MapTile.WidthInPixels);

        foreach (Point candidate in NavigationCandidateCells
            .CreateSequence(_map, targetCell, searchRadiusInTiles)
            .OrderBy(cell => GetSquaredDistance(cell, attackerCell))
            .ThenBy(cell => cell.Y)
            .ThenBy(cell => cell.X))
        {
            if (!_navigationMap.IsCellPassable(unitDefinition, candidate, reservedCells))
            {
                continue;
            }

            FixedVector2 position = UnitNavigationGrid.GetWorldPosition(candidate);
            if (CanFireFrom(attacker, definition, weapons, target, position))
            {
                return position;
            }
        }

        return null;
    }

    /// <summary>
    /// Reserves every navigation cell occupied by a selected destination.
    /// </summary>
    /// <param name="attacker">The unit receiving the destination.</param>
    /// <param name="destination">The selected world position.</param>
    /// <param name="reservedCells">The mutable reservation set.</param>
    internal static void Reserve(
        MobileEntity attacker,
        FixedVector2 destination,
        ISet<Point> reservedCells)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(reservedCells);
        UnitDefinition definition = UnitDefinitionCatalog.Get(attacker.DefinitionId);
        Point anchor = UnitNavigationGrid.GetCell(destination);
        foreach ((Point cell, int _) in UnitOccupancyFootprint.EnumerateTiles(definition, anchor, 0))
        {
            reservedCells.Add(cell);
        }
    }

    /// <summary>
    /// Gets whether at least one attack channel can fire from a prospective position.
    /// </summary>
    /// <param name="attacker">The unit whose owner is used.</param>
    /// <param name="definition">The attacker's combat definition.</param>
    /// <param name="weapons">The attacker's usable weapons.</param>
    /// <param name="target">The stationary target.</param>
    /// <param name="position">The prospective firing position.</param>
    /// <returns>Whether the position is ready to fire from.</returns>
    private bool CanFireFrom(
        MobileEntity attacker,
        CombatDefinition definition,
        IReadOnlyList<WeaponDefinition> weapons,
        StructureEntity target,
        FixedVector2 position) =>
        weapons.Any(weapon =>
            _evaluator.EvaluateFromPosition(
                position,
                attacker.OwnerId,
                definition,
                weapon,
                AttackTarget.FromEntity(target),
                allowAlliedTarget: true) == AttackReadiness.Ready);

    /// <summary>
    /// Gets the squared grid distance used to choose the shortest deterministic approach.
    /// </summary>
    /// <param name="first">The first cell.</param>
    /// <param name="second">The second cell.</param>
    /// <returns>The squared Euclidean distance.</returns>
    private static long GetSquaredDistance(Point first, Point second)
    {
        long dx = (long)first.X - second.X;
        long dy = (long)first.Y - second.Y;
        return checked(dx * dx + dy * dy);
    }
}
