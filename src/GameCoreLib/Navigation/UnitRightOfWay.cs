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
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Decides which of two mutually blocking units gives way and which keeps its route.
/// </summary>
/// <remarks>
/// Without this rule both units of a head-on blockage replan in the same tick. Each one plans
/// around the other as if it stood still, both pick the same side, and they meet again one
/// row further on. Here the unit that dodges first yields: it drives its escape route without
/// replanning, while the unit it yields to keeps its route and waits until the way is free.
/// The units are processed in their deterministic movement order, so a dodge recorded earlier
/// in the tick already stops the second unit from dodging as well.
/// </remarks>
internal sealed class UnitRightOfWay
{
    private const int MaximumYieldBlockedTicks = 40;
    private const int MaximumHoldBlockedTicks = 60;
    private const int MaximumYieldDistanceInTiles = 4;

    private readonly HashSet<Guid> _rightOfWayIds;

    /// <summary>
    /// Creates the rule state of one tick.
    /// </summary>
    /// <param name="rightOfWayIds">The units other units currently give way to.</param>
    private UnitRightOfWay(HashSet<Guid> rightOfWayIds)
    {
        _rightOfWayIds = rightOfWayIds;
    }

    /// <summary>
    /// Ends every finished or failed yield and collects the units that keep their routes.
    /// </summary>
    /// <remarks>
    /// A yield ends when the escape route has been driven, when the yielding unit has been
    /// stuck on it for too long, or when the two units have moved apart, which means the
    /// right-of-way unit has passed.
    /// </remarks>
    /// <param name="units">All living mobile entities of the tick.</param>
    /// <returns>The rule state of the tick.</returns>
    internal static UnitRightOfWay Create(IReadOnlyList<MobileEntity> units)
    {
        ArgumentNullException.ThrowIfNull(units);
        var unitsById = new Dictionary<Guid, MobileEntity>(units.Count);
        foreach (MobileEntity unit in units)
        {
            unitsById.Add(unit.Id, unit);
        }

        var rightOfWayIds = new HashSet<Guid>();
        foreach (MobileEntity unit in units)
        {
            if (unit.YieldingToEntityId is not Guid rightOfWayId)
            {
                continue;
            }

            if (unit.NavigationPath.Count == 0 ||
                unit.BlockedMovementTicks >= MaximumYieldBlockedTicks ||
                !unitsById.TryGetValue(rightOfWayId, out MobileEntity? rightOfWayUnit) ||
                GetDistanceInTiles(unit, rightOfWayUnit) > MaximumYieldDistanceInTiles)
            {
                unit.EndYielding();
                continue;
            }

            rightOfWayIds.Add(rightOfWayId);
        }

        return new UnitRightOfWay(rightOfWayIds);
    }

    /// <summary>
    /// Gets whether a unit must keep its current route instead of replanning it.
    /// </summary>
    /// <remarks>
    /// A yielding unit keeps its escape route. A unit others give way to keeps its route while
    /// it waits for them, but only for a bounded time, so a unit that is blocked by something
    /// else as well still finds another way eventually.
    /// </remarks>
    /// <param name="unit">The unit about to be routed.</param>
    /// <returns>Whether the route must not be replaced.</returns>
    internal bool KeepsRoute(MobileEntity unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return unit.YieldingToEntityId.HasValue ||
            (unit.BlockedMovementTicks > 0 &&
             unit.BlockedMovementTicks < MaximumHoldBlockedTicks &&
             _rightOfWayIds.Contains(unit.Id));
    }

    /// <summary>
    /// Records that a blocked unit just replanned its way around the unit blocking it.
    /// </summary>
    /// <remarks>
    /// Only whole-tile units take part: a unit that shares tiles is blocked by a full tile,
    /// not by one particular neighbor, and passes others inside the tile instead.
    /// </remarks>
    /// <param name="unit">The unit that replanned.</param>
    /// <param name="definition">Its unit definition.</param>
    /// <param name="previousWaypoint">The waypoint the unit was blocked at.</param>
    /// <param name="units">All living mobile entities of the tick.</param>
    internal void RecordDodge(
        MobileEntity unit,
        UnitDefinition definition,
        FixedVector2 previousWaypoint,
        IReadOnlyList<MobileEntity> units)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(units);
        if (definition.FootprintKind != UnitFootprintKind.Tile ||
            unit.NavigationPath.Count == 0 ||
            FindBlocker(unit, definition, previousWaypoint, units) is not MobileEntity blocker ||
            FindBlocker(unit, definition, unit.NavigationPath[0], units) == blocker)
        {
            // Without a unit to dodge, or with a new route that still runs into it, nobody
            // gives way and both units keep their usual retry behavior.
            return;
        }

        unit.BeginYielding(blocker.Id);
        _rightOfWayIds.Add(blocker.Id);
    }

    /// <summary>
    /// Finds the first ground unit that stands where a unit wants to go.
    /// </summary>
    /// <param name="unit">The moving unit.</param>
    /// <param name="definition">Its unit definition.</param>
    /// <param name="waypoint">The position the unit wants to occupy.</param>
    /// <param name="units">All living mobile entities in deterministic order.</param>
    /// <returns>The blocking unit, or null when no unit stands there.</returns>
    private static MobileEntity? FindBlocker(
        MobileEntity unit,
        UnitDefinition definition,
        FixedVector2 waypoint,
        IReadOnlyList<MobileEntity> units)
    {
        if (!UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
        {
            return null;
        }

        Rectangle footprint = UnitOccupancyFootprint.GetTileBounds(definition, waypoint);
        foreach (MobileEntity other in units)
        {
            if (other == unit)
            {
                continue;
            }

            UnitDefinition otherDefinition = UnitDefinitionCatalog.Get(other.DefinitionId);
            if (UnitOccupancyLayerResolver.OccupiesGround(other, otherDefinition) &&
                footprint.Intersects(
                    UnitOccupancyFootprint.GetTileBounds(otherDefinition, other.Position)))
            {
                return other;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the eight-way tile distance between two units.
    /// </summary>
    /// <param name="first">The first unit.</param>
    /// <param name="second">The second unit.</param>
    /// <returns>The larger of the horizontal and vertical tile distances.</returns>
    private static int GetDistanceInTiles(MobileEntity first, MobileEntity second)
    {
        Point firstCell = UnitNavigationGrid.GetCell(first.Position);
        Point secondCell = UnitNavigationGrid.GetCell(second.Position);
        return Math.Max(
            Math.Abs(firstCell.X - secondCell.X),
            Math.Abs(firstCell.Y - secondCell.Y));
    }
}
