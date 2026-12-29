/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Actions;

/// <summary>
/// Resolves a reachable approach cell and a scripted point inside a repair target.
/// </summary>
internal sealed class BuildingRepairEntryResolver
{
    private readonly GameMap _map;
    private readonly UnitNavigationMap _navigationMap;
    private readonly IUnitPathfinder _pathfinder;

    /// <summary>
    /// Creates a resolver for one current map state.
    /// </summary>
    /// <param name="map">The map containing terrain and structure obstacles.</param>
    internal BuildingRepairEntryResolver(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _navigationMap = new UnitNavigationMap(map);
        _pathfinder = UnitPathfinderFactory.Create(_navigationMap);
    }

    /// <summary>
    /// Finds the shortest deterministic reachable cell immediately outside a building.
    /// </summary>
    /// <param name="unit">The repair unit.</param>
    /// <param name="building">The repair target.</param>
    /// <param name="approachPosition">Receives the reachable tile-grid position.</param>
    /// <returns>Whether an exact reachable approach cell exists.</returns>
    internal bool TryResolveApproach(
        MobileEntity unit,
        StructureEntity building,
        out FixedVector2 approachPosition)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(building);
        UnitDefinition unitDefinition = UnitDefinitionCatalog.Get(unit.DefinitionId);
        Rectangle bounds = GetBuildingBounds(building);
        Point start = UnitNavigationGrid.GetCell(unit.Position);
        Point? selected = null;
        (int PathLength, int Distance, int Row, int Column) bestRank = default;
        foreach (Point cell in EnumeratePerimeter(bounds))
        {
            Rectangle unitBounds = UnitNavigationGrid.GetFootprintBounds(
                cell,
                unitDefinition.NavigationSizeInTiles);
            if (!UnitNavigationGrid.IsInsideMap(_map, unitBounds) ||
                !_navigationMap.IsCellPassable(unitDefinition, cell))
            {
                continue;
            }

            IReadOnlyList<FixedVector2> path = start == cell
                ? []
                : _pathfinder.FindPath(unit, cell);
            if (start != cell &&
                (path.Count == 0 || UnitNavigationGrid.GetCell(path[^1]) != cell))
            {
                continue;
            }

            var rank = (path.Count, GetDistanceToBounds(cell, bounds), cell.Y, cell.X);
            if (selected is null || rank.CompareTo(bestRank) < 0)
            {
                selected = cell;
                bestRank = rank;
            }
        }

        if (selected is not Point bestCell)
        {
            approachPosition = default;
            return false;
        }

        approachPosition = UnitNavigationGrid.GetWorldPosition(bestCell);
        return true;
    }

    /// <summary>
    /// Finds the nearest occupied target cell reached by the final scripted entry step.
    /// </summary>
    /// <param name="unit">The repair unit standing at its approach position.</param>
    /// <param name="building">The repair target.</param>
    /// <returns>The deterministic entry point inside the target footprint.</returns>
    internal static FixedVector2 ResolveEntryPosition(MobileEntity unit, StructureEntity building)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(building);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(building.DefinitionId);
        Rectangle bounds = GetBuildingBounds(building);
        Point approach = UnitNavigationGrid.GetCell(unit.Position);
        Point? selected = null;
        int bestDistance = int.MaxValue;
        for (int row = 0; row < definition.Footprint.HeightInTiles; row++)
        {
            for (int column = 0; column < definition.Footprint.WidthInTiles; column++)
            {
                if (definition.Footprint.IsOccupiedCell(column, row))
                {
                    Point cell = new(bounds.Left + column, bounds.Top + row);
                    int distance = Math.Abs(cell.X - approach.X) + Math.Abs(cell.Y - approach.Y);
                    // Row-major traversal keeps the lowest Y, then X, when distances tie.
                    if (selected is null || distance < bestDistance)
                    {
                        selected = cell;
                        bestDistance = distance;
                    }
                }
            }
        }

        return UnitNavigationGrid.GetWorldPosition(selected
            ?? throw new InvalidOperationException("The building footprint has no occupied cells."));
    }

    /// <summary>
    /// Resolves the complete reserved tile rectangle of one building.
    /// </summary>
    private static Rectangle GetBuildingBounds(StructureEntity building)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(building.DefinitionId);
        Point anchor = UnitNavigationGrid.GetContainingCell(building.Position);
        return definition.Footprint.GetTileBounds(anchor.X, anchor.Y);
    }

    /// <summary>
    /// Enumerates each cell around a rectangle exactly once.
    /// </summary>
    private static IEnumerable<Point> EnumeratePerimeter(Rectangle bounds)
    {
        for (int column = bounds.Left - 1; column <= bounds.Right; column++)
        {
            yield return new Point(column, bounds.Top - 1);
            yield return new Point(column, bounds.Bottom);
        }

        for (int row = bounds.Top; row < bounds.Bottom; row++)
        {
            yield return new Point(bounds.Left - 1, row);
            yield return new Point(bounds.Right, row);
        }
    }

    /// <summary>
    /// Gets the Manhattan distance from one cell to the nearest cell of a rectangle.
    /// </summary>
    private static int GetDistanceToBounds(Point cell, Rectangle bounds)
    {
        int x = Math.Clamp(cell.X, bounds.Left, bounds.Right - 1);
        int y = Math.Clamp(cell.Y, bounds.Top, bounds.Bottom - 1);
        return Math.Abs(cell.X - x) + Math.Abs(cell.Y - y);
    }
}
