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
/// Runs infantry over when a vehicle drives onto the tile they stand on.
/// </summary>
/// <remarks>
/// Being crushed ignores armour, hit points, and veteran rank alike: a soldier caught under a
/// tank is simply gone. The one way out is to jump aside, which usually works but needs
/// somewhere to jump to.
/// </remarks>
public sealed class CrushSystem
{
    private static readonly Point[] EvadeOffsets =
    [
        new(0, -1),
        new(1, -1),
        new(1, 0),
        new(1, 1),
        new(0, 1),
        new(-1, 1),
        new(-1, 0),
        new(-1, -1),
    ];

    /// <summary>The chance in percent that a soldier gets out of the way.</summary>
    public const int EvadeChancePercent = 78;

    private readonly GameMap _map;
    private readonly DamageResolver _damage;

    /// <summary>
    /// Creates a crush system for one map.
    /// </summary>
    /// <param name="map">The map being simulated.</param>
    /// <param name="damage">The resolver that removes the crushed unit.</param>
    public CrushSystem(GameMap map, DamageResolver damage)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(damage);
        _map = map;
        _damage = damage;
    }

    /// <summary>
    /// Runs over every soldier standing where a vehicle now is.
    /// </summary>
    /// <returns>The number of units crushed this tick.</returns>
    public int AdvanceTick()
    {
        Vehicle[] vehicles = _map.Entities
            .OfType<Vehicle>()
            .Where(vehicle => !vehicle.IsDestroyed && vehicle.Velocity != FixedVector2.Zero)
            .OrderBy(vehicle => vehicle.Id)
            .ToArray();
        if (vehicles.Length == 0)
        {
            return 0;
        }

        int crushed = 0;
        foreach (Infantry victim in _map.Entities
            .OfType<Infantry>()
            .Where(unit => !unit.IsDestroyed)
            .OrderBy(unit => unit.Id)
            .ToArray())
        {
            Point tile = CombatGeometry.ToTile(victim.Position);
            Vehicle? vehicle = Array.Find(
                vehicles,
                candidate => !_damage.AreAllied(candidate.OwnerId, victim.OwnerId) &&
                    CombatGeometry.ToTile(candidate.Position) == tile);
            if (vehicle is null)
            {
                continue;
            }

            if (victim.NextRandomChance(EvadeChancePercent) && TryEvade(victim))
            {
                continue;
            }

            _damage.Apply(
                victim,
                victim.HitPoints,
                new DamageSource(vehicle.OwnerId, vehicle, DamageCause.Crushing),
                wasCrushed: true,
                ignoresArmor: true);
            if (victim.IsDestroyed)
            {
                crushed++;
            }
        }

        return crushed;
    }

    /// <summary>
    /// Moves one threatened infantry unit to the first free neighbouring sub-cell.
    /// </summary>
    /// <param name="victim">The infantry unit attempting to evade.</param>
    /// <returns>Whether a legal neighbouring position was found.</returns>
    private bool TryEvade(Infantry victim)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(victim.DefinitionId);
        Point origin = UnitNavigationGrid.GetCell(victim.Position);
        var navigationMap = new UnitNavigationMap(_map, _damage.Match);
        foreach (Point offset in EvadeOffsets)
        {
            var cell = new Point(origin.X + offset.X, origin.Y + offset.Y);
            if (!navigationMap.CanTraverse(definition, origin, cell))
            {
                continue;
            }

            int occupiedMask = GetOccupiedMask(victim, cell);
            int slot = UnitSubCell.SelectFreeSlot(occupiedMask);
            if (slot == UnitSubCell.NoFreeSlot)
            {
                continue;
            }

            FixedVector2 position = UnitSubCell.GetWorldPosition(cell, slot);
            victim.AssignDestination(position);
            victim.ApplyMovement(
                position,
                new FixedVector2(
                    position.X - victim.Position.X,
                    position.Y - victim.Position.Y),
                victim.BodyAngle);
            victim.CompleteMovement();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Gets the sub-cells occupied by other ground units in one prospective evade tile.
    /// </summary>
    /// <param name="victim">The unit excluded from occupancy.</param>
    /// <param name="cell">The prospective destination tile.</param>
    /// <returns>The occupied four-bit sub-cell mask.</returns>
    private int GetOccupiedMask(Infantry victim, Point cell)
    {
        int occupiedMask = 0;
        foreach (MobileEntity unit in _map.Entities
            .OfType<MobileEntity>()
            .Where(unit => !unit.IsDestroyed && !ReferenceEquals(unit, victim)))
        {
            UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
            if (!UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            foreach ((Point occupiedCell, int unitMask) in
                UnitOccupancyFootprint.EnumerateTiles(definition, unit.Position))
            {
                if (occupiedCell == cell)
                {
                    occupiedMask |= unitMask;
                }
            }
        }

        return occupiedMask;
    }
}
