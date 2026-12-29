/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Actions;

/// <summary>Defines technician access to CCE technology bunkers.</summary>
public static class TechBunkerPolicy
{
    /// <summary>Gets whether an owned technician can open an unused bunker.</summary>
    public static bool CanEnter(MobileEntity unit, TechBunker bunker, int playerId)
    {
        ArgumentNullException.ThrowIfNull(bunker);
        return BuildingRepairPolicy.CanRepair(unit, playerId) && !bunker.IsOpened;
    }

    /// <summary>Gets the obstacle bounds used by CCE navigation.</summary>
    internal static Rectangle GetBounds(TechBunker bunker)
    {
        Point anchor = UnitNavigationGrid.GetContainingCell(bunker.Position);
        return new Rectangle(anchor.X, anchor.Y, 1, 1);
    }

    /// <summary>Finds the nearest reachable cell outside a bunker's obstacle footprint.</summary>
    internal static bool TryResolveApproach(GameMap map, MobileEntity unit, TechBunker bunker, out FixedVector2 position)
    {
        var navigation = new UnitNavigationMap(map);
        IUnitPathfinder pathfinder = UnitPathfinderFactory.Create(navigation);
        UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        Rectangle bounds = GetBounds(bunker);
        Point start = UnitNavigationGrid.GetCell(unit.Position);
        Point? best = null;
        int bestLength = int.MaxValue;
        for (int row = bounds.Top - 1; row <= bounds.Bottom; row++)
        {
            for (int column = bounds.Left - 1; column <= bounds.Right; column++)
            {
                var cell = new Point(column, row);
                if (bounds.Contains(cell) || !navigation.IsCellPassable(definition, cell))
                {
                    continue;
                }

                IReadOnlyList<FixedVector2> path = start == cell ? [] : pathfinder.FindPath(unit, cell);
                if (start != cell && (path.Count == 0 || UnitNavigationGrid.GetCell(path[^1]) != cell))
                {
                    continue;
                }

                if (path.Count < bestLength)
                {
                    best = cell;
                    bestLength = path.Count;
                }
            }
        }

        position = best is Point target ? UnitNavigationGrid.GetWorldPosition(target) : default;
        return best.HasValue;
    }
}
