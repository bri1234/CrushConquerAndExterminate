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

using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Provides shared deterministic passability rules independently of a pathfinding algorithm.
/// </summary>
internal sealed class UnitNavigationMap
{
    private readonly GameMap _map;
    private readonly MultiplayerMatchState? _match;
    private readonly NavigationObstacleSnapshot _obstacles;
    private GridSelection? _lastGrid;

    /// <summary>Gets the map width in navigation cells.</summary>
    internal int WidthInTiles => _map.WidthInTiles;

    /// <summary>Gets the map height in navigation cells.</summary>
    internal int HeightInTiles => _map.HeightInTiles;

    /// <summary>Keep free flight inside the camera bounds even while turning at the edge.</summary>
    internal FixedVector2 ClampFlight(FixedVector2 position)
    {
        int margin = _map.HasHiddenBorder ? GameMap.HiddenBorderTiles : 0;
        long tile = MapTile.WidthInPixels * Fixed64.OneRaw;
        long minimum = margin * tile;
        return FixedVector2.FromRaw(
            Math.Clamp(position.X.RawValue, minimum, (WidthInTiles - margin - 1) * tile),
            Math.Clamp(position.Y.RawValue, minimum, (HeightInTiles - margin - 1) * tile));
    }

    /// <summary>
    /// Creates navigation rules for one current map state.
    /// </summary>
    /// <param name="map">The map containing terrain and structures.</param>
    /// <param name="match">The optional current team relationships.</param>
    internal UnitNavigationMap(GameMap map, MultiplayerMatchState? match = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _match = match;
        _obstacles = map.NavigationCache?.GetSnapshot(map) ?? NavigationObstacleSnapshot.Create(map);
    }

    /// <summary>
    /// Gets a current threat snapshot from one player's perspective.
    /// </summary>
    /// <remarks>
    /// On a gameplay map the snapshot is shared and reused until an enemy attack area changes.
    /// </remarks>
    /// <param name="playerId">The player whose enemies contribute threats.</param>
    /// <returns>The player-specific threat map.</returns>
    internal PlayerThreatMap GetThreatMap(int playerId) =>
        _map.NavigationCache?.GetThreatMap(_map, playerId, _match) ?? new(_map, playerId, _match);

    /// <summary>Gets whether two owners are the same player or current allies.</summary>
    /// <param name="firstOwnerId">The first entity owner.</param>
    /// <param name="secondOwnerId">The second entity owner.</param>
    /// <returns>Whether navigation treats the owners as allied.</returns>
    internal bool AreAllied(int firstOwnerId, int secondOwnerId) =>
        _match?.AreAllied(firstOwnerId, secondOwnerId) ??
        firstOwnerId > 0 && firstOwnerId == secondOwnerId;

    /// <summary>
    /// Gets whether a structure covers the footprint of one unit definition at an anchor cell.
    /// </summary>
    /// <param name="definition">The unit movement and size definition.</param>
    /// <param name="anchor">The anchor cell.</param>
    /// <returns>Whether the terrain permits the anchor but a structure occupies part of its footprint.</returns>
    internal bool IsStructureCell(UnitDefinition definition, Point anchor)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetGrid(definition).GetState(anchor) == StaticAnchorState.Structure;
    }

    /// <summary>
    /// Gets whether one unit definition can occupy an anchor cell.
    /// </summary>
    /// <param name="definition">The unit movement and size definition.</param>
    /// <param name="anchor">The prospective anchor cell.</param>
    /// <param name="temporaryBlockedCells">Optional dynamic obstacle cells.</param>
    /// <returns>Whether terrain, structures, bounds, and temporary obstacles permit occupancy.</returns>
    internal bool IsCellPassable(
        UnitDefinition definition,
        Point anchor,
        IReadOnlySet<Point>? temporaryBlockedCells = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (GetGrid(definition).GetState(anchor) != StaticAnchorState.Free)
        {
            return false;
        }

        if (temporaryBlockedCells is null)
        {
            return true;
        }

        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                if (temporaryBlockedCells.Contains(new Point(column, row)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Gets whether a path search without mobile obstacles would lead a unit exactly onto a target.
    /// </summary>
    /// <param name="definition">The unit movement and size definition.</param>
    /// <param name="start">The unit's current anchor cell.</param>
    /// <param name="target">The requested anchor cell.</param>
    /// <returns>Whether terrain and structures connect the start with the target.</returns>
    internal bool IsReachable(UnitDefinition definition, Point start, Point target)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetGrid(definition).IsReachable(start, target);
    }

    /// <summary>
    /// Gets whether an aircraft may touch down with its anchor on one cell.
    /// </summary>
    /// <remarks>
    /// Aircraft ignore terrain while flying, so landing is validated against the terrain
    /// group of ground vehicles instead of the aircraft's own movement mask.
    /// </remarks>
    /// <param name="definition">The landing aircraft's definition.</param>
    /// <param name="anchor">The prospective landing anchor cell.</param>
    /// <param name="occupiedCells">Optional cells already taken by units on the ground.</param>
    /// <returns>Whether bounds, terrain, structures, and units permit landing.</returns>
    internal bool IsLandingCellAvailable(
        UnitDefinition definition,
        Point anchor,
        IReadOnlySet<Point>? occupiedCells = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        if (!UnitNavigationGrid.IsInsideMap(_map, footprint))
        {
            return false;
        }

        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                var cell = new Point(column, row);
                if (occupiedCells?.Contains(cell) == true ||
                    _obstacles.HasStructure(column, row) ||
                    !TerrainMovementCatalog.IsPassable(
                        AircraftFlightRules.LandingTerrainMask,
                        _map.Tiles[column, row].Terrain))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Gets whether a unit can legally traverse one adjacent grid step.
    /// </summary>
    /// <param name="definition">The unit movement and size definition.</param>
    /// <param name="from">The current anchor cell.</param>
    /// <param name="to">The prospective adjacent anchor cell.</param>
    /// <param name="temporaryBlockedCells">Optional dynamic obstacle cells.</param>
    /// <returns>Whether the destination and any diagonal corner cells are passable.</returns>
    internal bool CanTraverse(
        UnitDefinition definition,
        Point from,
        Point to,
        IReadOnlySet<Point>? temporaryBlockedCells = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        int horizontalOffset = to.X - from.X;
        int verticalOffset = to.Y - from.Y;
        if ((horizontalOffset == 0 && verticalOffset == 0) ||
            Math.Abs(horizontalOffset) > 1 ||
            Math.Abs(verticalOffset) > 1 ||
            !IsCellPassable(definition, to, temporaryBlockedCells))
        {
            return false;
        }

        return horizontalOffset == 0 ||
            verticalOffset == 0 ||
            (IsCellPassable(
                definition,
                new Point(from.X + horizontalOffset, from.Y),
                temporaryBlockedCells) &&
             IsCellPassable(
                definition,
                new Point(from.X, from.Y + verticalOffset),
                temporaryBlockedCells));
    }

    /// <summary>
    /// Evaluates one adjacent step with shared blockage and player-specific threat costs.
    /// </summary>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="from">The current anchor cell.</param>
    /// <param name="to">The prospective adjacent anchor cell.</param>
    /// <param name="profile">The unit's current traversal and risk profile.</param>
    /// <param name="threatMap">The moving player's threat map.</param>
    /// <param name="dynamicObstacles">Optional classified mobile obstacle cells.</param>
    /// <returns>The accepted step classification and cost, or <see langword="null"/>.</returns>
    internal NavigationTraversalResult? EvaluateTraversal(
        UnitDefinition definition,
        Point from,
        Point to,
        NavigationTraversalProfile profile,
        PlayerThreatMap threatMap,
        IReadOnlyDictionary<Point, NavigationMoveType>? dynamicObstacles = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(threatMap);
        int horizontalOffset = to.X - from.X;
        int verticalOffset = to.Y - from.Y;
        if ((horizontalOffset == 0 && verticalOffset == 0) ||
            Math.Abs(horizontalOffset) > 1 ||
            Math.Abs(verticalOffset) > 1)
        {
            return null;
        }

        NavigationMoveType moveType = EvaluateAnchor(
            definition,
            to,
            profile,
            dynamicObstacles);
        if (horizontalOffset != 0 && verticalOffset != 0)
        {
            moveType = Max(
                moveType,
                EvaluateAnchor(
                    definition,
                    new Point(from.X + horizontalOffset, from.Y),
                    profile,
                    dynamicObstacles));
            moveType = Max(
                moveType,
                EvaluateAnchor(
                    definition,
                    new Point(from.X, from.Y + verticalOffset),
                    profile,
                    dynamicObstacles));
        }

        if (moveType > profile.MaximumMoveType)
        {
            return null;
        }

        int blockageCost = moveType switch
        {
            NavigationMoveType.Free => 0,
            NavigationMoveType.MovingBlock => 20,
            NavigationMoveType.TemporaryBlock => 60,
            NavigationMoveType.Destroyable => 80,
            NavigationMoveType.Impassable => throw new InvalidOperationException(
                "An impassable navigation step cannot be accepted."),
            _ => throw new InvalidOperationException(
                "The evaluated navigation step has an unknown move type."),
        };
        int threatCost = checked(threatMap.GetThreat(to) * profile.ThreatCostPerLevel);
        return new NavigationTraversalResult(
            moveType,
            checked(blockageCost + threatCost));
    }

    /// <summary>
    /// Gets the classification of one prospective anchor footprint.
    /// </summary>
    /// <param name="definition">The moving unit definition.</param>
    /// <param name="anchor">The prospective anchor.</param>
    /// <param name="profile">The moving unit's traversal profile.</param>
    /// <param name="dynamicObstacles">Optional classified mobile obstacle cells.</param>
    /// <returns>The most restrictive cell classification touched by the footprint.</returns>
    internal NavigationMoveType EvaluateAnchor(
        UnitDefinition definition,
        Point anchor,
        NavigationTraversalProfile profile,
        IReadOnlyDictionary<Point, NavigationMoveType>? dynamicObstacles = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(profile);
        StaticAnchorState staticState = GetGrid(definition).GetState(anchor);
        if (staticState == StaticAnchorState.Blocked)
        {
            return NavigationMoveType.Impassable;
        }

        if (staticState == StaticAnchorState.Free && dynamicObstacles is null)
        {
            return NavigationMoveType.Free;
        }

        Rectangle footprint = UnitNavigationGrid.GetFootprintBounds(
            anchor,
            definition.NavigationSizeInTiles);
        NavigationMoveType result = NavigationMoveType.Free;
        if (staticState == StaticAnchorState.Free)
        {
            // Terrain and structures leave the footprint free, so only mobile units can restrict it.
            for (int row = footprint.Top; row < footprint.Bottom; row++)
            {
                for (int column = footprint.Left; column < footprint.Right; column++)
                {
                    if (dynamicObstacles!.TryGetValue(new Point(column, row), out NavigationMoveType dynamicType))
                    {
                        result = Max(result, dynamicType);
                    }
                }
            }

            return result;
        }

        // The footprint touches a structure on passable terrain: whether the structure can be
        // attacked depends on the moving player, so it is classified cell by cell.
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                var cell = new Point(column, row);
                if (dynamicObstacles?.TryGetValue(cell, out NavigationMoveType dynamicType) == true)
                {
                    result = Max(result, dynamicType);
                }

                if (_obstacles.TryGetStructure(column, row, out StructureObstacle obstacle))
                {
                    NavigationMoveType structureType = obstacle.OwnerId > 0 &&
                        !AreAllied(obstacle.OwnerId, profile.PlayerId) &&
                        profile.CanAttack
                        ? NavigationMoveType.Destroyable
                        : NavigationMoveType.Impassable;
                    result = Max(result, structureType);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Gets the static passability grid of one unit definition.
    /// </summary>
    /// <remarks>
    /// A path search asks for the same definition thousands of times in a row, so the last
    /// answer is kept. It is stored as one immutable pair, which a concurrent reader can never
    /// see half updated.
    /// </remarks>
    /// <param name="definition">The unit movement and size definition.</param>
    /// <returns>The grid of the definition's movement class.</returns>
    private StaticNavigationGrid GetGrid(UnitDefinition definition)
    {
        GridSelection? last = _lastGrid;
        if (last is not null && ReferenceEquals(last.Definition, definition))
        {
            return last.Grid;
        }

        StaticNavigationGrid grid = _obstacles.GetGrid(definition);
        _lastGrid = new GridSelection(definition, grid);
        return grid;
    }

    /// <summary>
    /// Gets the more restrictive of two navigation classifications.
    /// </summary>
    /// <param name="first">The first classification.</param>
    /// <param name="second">The second classification.</param>
    /// <returns>The classification with the higher retry threshold.</returns>
    private static NavigationMoveType Max(
        NavigationMoveType first,
        NavigationMoveType second) =>
        first >= second ? first : second;

    /// <summary>
    /// Remembers which grid belongs to the most recently requested unit definition.
    /// </summary>
    /// <param name="Definition">The requested unit definition.</param>
    /// <param name="Grid">The grid of its movement class.</param>
    private sealed record GridSelection(UnitDefinition Definition, StaticNavigationGrid Grid);
}
