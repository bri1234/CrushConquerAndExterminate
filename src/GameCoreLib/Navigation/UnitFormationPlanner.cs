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
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Assigns deterministic, non-overlapping tile destinations around a group target.
/// </summary>
public static class UnitFormationPlanner
{
    /// <summary>
    /// Creates stable formation destinations for known mobile entities.
    /// </summary>
    /// <param name="map">The map supplying terrain and static obstacles.</param>
    /// <param name="units">The units that should receive individual destinations.</param>
    /// <param name="requestedDestination">The group target in world pixels.</param>
    /// <returns>One destination per placeable unit, ordered by footprint size and identifier.</returns>
    public static IReadOnlyList<UnitMoveTarget> CreateTargets(
        GameMap map,
        IEnumerable<MobileEntity> units,
        FixedVector2 requestedDestination)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(units);

        Point requestedCell = UnitNavigationGrid.GetCell(requestedDestination);
        MobileEntity[] selectedUnits = units
            .Where(unit => UnitDefinitionCatalog.TryGet(unit.DefinitionId, out _))
            .DistinctBy(unit => unit.Id)
            .OrderByDescending(unit =>
                UnitDefinitionCatalog.Get(unit.DefinitionId).NavigationSizeInTiles)
            .ThenBy(unit => unit.Id)
            .ToArray();
        if (selectedUnits.Length == 0)
        {
            return [];
        }

        var targets = new List<UnitMoveTarget>(selectedUnits.Length);
        HashSet<Guid> selectedIds = selectedUnits.Select(unit => unit.Id).ToHashSet();
        var placementSearch = new UnitFormationPlacementSearch(
            map,
            requestedCell,
            selectedIds);

        foreach (MobileEntity unit in selectedUnits)
        {
            UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
            if (placementSearch.FindAndReserveDestination(definition) is not
                UnitFormationPlacement placement)
            {
                continue;
            }

            FixedVector2 destination = definition.FootprintKind == UnitFootprintKind.SubCell
                ? UnitSubCell.GetWorldPosition(placement.Cell, placement.Slot)
                : UnitNavigationGrid.GetWorldPosition(placement.Cell);
            targets.Add(new UnitMoveTarget(unit.Id, destination));
        }

        return targets;
    }

}
