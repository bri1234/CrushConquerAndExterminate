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
using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Combat;

/// <summary>
/// Decides whether a shot can travel from one map tile to another.
/// </summary>
public sealed class LineOfSight
{
    /// <summary>The first terrain attribute that describes a cliff edge.</summary>
    private const TerrainAttribute FirstCliff = TerrainAttribute.CliffSouth;

    /// <summary>The number of shooting directions the cliff table distinguishes.</summary>
    private const int DirectionCount = 8;

    /// <summary>
    /// Tells for each cliff attribute and shooting direction whether a shot passes.
    /// </summary>
    /// <remarks>
    /// One row per cliff edge from <see cref="TerrainAttribute.CliffSouth"/> through
    /// <see cref="TerrainAttribute.CliffSouthEast"/>, one column per eight-way direction
    /// starting at north and turning clockwise. Every edge lets exactly three of the eight
    /// directions through, which is what makes a cliff cover from some angles but not others.
    /// </remarks>
    private static readonly bool[,] CliffPasses = CreateCliffTable();

    /// <summary>
    /// Determines whether one directional cliff tile permits a shot in the supplied direction.
    /// </summary>
    /// <param name="terrain">The directional cliff terrain to evaluate.</param>
    /// <param name="horizontalDirection">The shot direction on the horizontal axis, from -1 to 1.</param>
    /// <param name="verticalDirection">The shot direction on the vertical axis, from -1 to 1.</param>
    /// <returns>Whether the directional cliff rule lets the shot pass.</returns>
    public static bool DoesCliffPermitShot(
        TerrainAttribute terrain,
        int horizontalDirection,
        int verticalDirection)
    {
        int cliff = terrain - FirstCliff;
        if ((uint)cliff >= CliffPasses.GetLength(0))
        {
            throw new ArgumentOutOfRangeException(nameof(terrain), "Terrain must be a cliff edge.");
        }

        if (horizontalDirection is < -1 or > 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(horizontalDirection),
                "The horizontal direction must be from -1 through 1.");
        }

        if (verticalDirection is < -1 or > 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(verticalDirection),
                "The vertical direction must be from -1 through 1.");
        }

        if (horizontalDirection == 0 && verticalDirection == 0)
        {
            throw new ArgumentException("A non-zero eight-way direction is required.");
        }

        byte angle = KkndDirectionAngle.FromVector(
            horizontalDirection,
            verticalDirection,
            fallback: 0);
        return CliffPasses[cliff, KkndDirectionAngle.ToEightDirection(angle)];
    }

    private readonly GameMap _map;
    private readonly CombatTickIndex _index;

    /// <summary>
    /// Creates a line-of-sight test for one map state.
    /// </summary>
    /// <param name="map">The map whose terrain and walls are evaluated.</param>
    /// <remarks>
    /// The wall tiles are collected once, so the test stays cheap when a tick evaluates many
    /// shots. Create a new instance after walls are built or destroyed.
    /// </remarks>
    public LineOfSight(GameMap map)
        : this(map, new CombatTickIndex(map))
    {
    }

    /// <summary>
    /// Creates a line-of-sight test sharing one combat tick index.
    /// </summary>
    /// <param name="map">The map whose terrain is evaluated.</param>
    /// <param name="index">The shared index containing current wall tiles.</param>
    internal LineOfSight(GameMap map, CombatTickIndex index)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(index);
        _map = map;
        _index = index;
    }

    /// <summary>
    /// Determines whether a shot reaches its target without being blocked.
    /// </summary>
    /// <param name="from">The shooter position in world coordinates.</param>
    /// <param name="to">The target position in world coordinates.</param>
    /// <param name="flags">The flags of the weapon being fired.</param>
    /// <param name="target">
    /// The intended target, whose own footprint never blocks the shot at it. Passing
    /// <see langword="null"/> tests the bare line without that exception.
    /// </param>
    /// <returns>Whether the line is clear.</returns>
    public bool IsClear(
        FixedVector2 from,
        FixedVector2 to,
        WeaponFlags flags,
        GameEntity? target = null)
    {
        if (flags.HasFlag(WeaponFlags.SkipLineOfSight))
        {
            return true;
        }

        Point start = CombatGeometry.ToTile(from);
        Point end = CombatGeometry.ToTile(to);
        if (start == end)
        {
            return true;
        }

        int direction = GetEightWayDirection(from, to);
        bool wallsBlock = !flags.HasFlag(WeaponFlags.WallsDoNotBlockSight);

        foreach (Point tile in TraceTiles(start, end))
        {
            if (!IsTilePassable(tile, direction, wallsBlock) ||
                IsBlockedByStructure(tile, target))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Determines whether a structure standing on one tile stops the shot.
    /// </summary>
    /// <param name="tile">The tile the shot passes over.</param>
    /// <param name="target">The intended target, or <see langword="null"/>.</param>
    /// <returns>Whether a structure other than the target covers the tile.</returns>
    /// <remarks>
    /// A large building covers several tiles, so the shot at it crosses its own footprint
    /// before reaching the anchor tile. Comparing identity rather than position is what keeps
    /// a three-by-three factory attackable.
    /// </remarks>
    private bool IsBlockedByStructure(Point tile, GameEntity? target) =>
        _index.TryGetBlockingStructure(tile, out StructureEntity? structure) &&
        structure is not null &&
        structure.Id != target?.Id;

    /// <summary>
    /// Finds the first object that physically blocks a weapon marked for blocker redirection.
    /// </summary>
    /// <param name="from">The shooter position.</param>
    /// <param name="to">The intended target position.</param>
    /// <param name="flags">The weapon flags.</param>
    /// <param name="target">The intended target, which is never its own blocker.</param>
    /// <param name="blocker">Receives the first blocking fence or building.</param>
    /// <returns>Whether the shot may be redirected onto an object in the way.</returns>
    internal bool TryGetBlockingObject(
        FixedVector2 from,
        FixedVector2 to,
        WeaponFlags flags,
        GameEntity? target,
        out StructureEntity? blocker)
    {
        blocker = null;
        if (!flags.HasFlag(WeaponFlags.RedirectToBlocker) ||
            flags.HasFlag(WeaponFlags.SkipLineOfSight) ||
            flags.HasFlag(WeaponFlags.WallsDoNotBlockSight))
        {
            return false;
        }

        Point start = CombatGeometry.ToTile(from);
        Point end = CombatGeometry.ToTile(to);
        int direction = GetEightWayDirection(from, to);
        foreach (Point tile in TraceTiles(start, end))
        {
            if (_index.TryGetFence(tile, out Fence? fence))
            {
                blocker = fence;
                return true;
            }

            if (_index.TryGetBlockingStructure(tile, out StructureEntity? structure) &&
                structure is not null &&
                structure.Id != target?.Id)
            {
                blocker = structure;
                return true;
            }

            if (!IsTilePassable(tile, direction, wallsBlock: false))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a shot passes over one tile between shooter and target.
    /// </summary>
    /// <param name="tile">The tile to test.</param>
    /// <param name="direction">The eight-way shooting direction.</param>
    /// <param name="wallsBlock">Whether wall segments stop the shot.</param>
    /// <returns>Whether the shot continues past the tile.</returns>
    private bool IsTilePassable(Point tile, int direction, bool wallsBlock)
    {
        if ((uint)tile.X >= (uint)_map.WidthInTiles || (uint)tile.Y >= (uint)_map.HeightInTiles)
        {
            return false;
        }

        TerrainAttribute terrain = _map.Tiles[tile.X, tile.Y].Terrain;
        int cliff = terrain - FirstCliff;
        if ((uint)cliff < CliffPasses.GetLength(0))
        {
            // A cliff edge decides on its own; no further test applies to that tile.
            return CliffPasses[cliff, direction];
        }

        if (terrain.IsImpassable())
        {
            return false;
        }

        return !wallsBlock ||
            !_index.TryGetFence(tile, out Fence? fence) ||
            fence!.IsDestroyed;
    }

    /// <summary>
    /// Walks the tiles strictly between two tiles along a Bresenham line.
    /// </summary>
    /// <param name="start">The shooter tile, which is not returned.</param>
    /// <param name="end">The target tile, which is not returned.</param>
    /// <returns>The intermediate tiles in travel order.</returns>
    internal static IEnumerable<Point> TraceTiles(Point start, Point end)
    {
        int deltaX = Math.Abs(end.X - start.X);
        int deltaY = Math.Abs(end.Y - start.Y);
        int stepX = start.X < end.X ? 1 : -1;
        int stepY = start.Y < end.Y ? 1 : -1;
        int error = deltaX - deltaY;
        int x = start.X;
        int y = start.Y;

        while (true)
        {
            int doubledError = error * 2;
            if (doubledError > -deltaY)
            {
                error -= deltaY;
                x += stepX;
            }

            if (doubledError < deltaX)
            {
                error += deltaX;
                y += stepY;
            }

            if (x == end.X && y == end.Y)
            {
                yield break;
            }

            yield return new Point(x, y);
        }
    }

    /// <summary>
    /// Reduces the direction from shooter to target to one of eight compass directions.
    /// </summary>
    /// <param name="from">The shooter position in world coordinates.</param>
    /// <param name="to">The target position in world coordinates.</param>
    /// <returns>The direction index, where zero is north and two is east.</returns>
    private static int GetEightWayDirection(FixedVector2 from, FixedVector2 to)
    {
        byte angle = KkndDirectionAngle.FromVector(
            (to.X - from.X).RawValue,
            (to.Y - from.Y).RawValue,
            fallback: 0);
        return KkndDirectionAngle.ToEightDirection(angle);
    }

    /// <summary>Builds the cliff visibility table.</summary>
    /// <returns>The eight-by-eight table of passable direction combinations.</returns>
    private static bool[,] CreateCliffTable()
    {
        byte[][] rows =
        [
            [0, 0, 0, 1, 1, 1, 0, 0], // CliffSouth
            [1, 1, 0, 0, 0, 0, 0, 1], // CliffNorth
            [0, 0, 0, 0, 0, 1, 1, 1], // CliffWest
            [0, 1, 1, 1, 0, 0, 0, 0], // CliffEast
            [1, 0, 0, 0, 0, 0, 1, 1], // CliffNorthWest
            [1, 1, 1, 0, 0, 0, 0, 0], // CliffNorthEast
            [0, 0, 0, 0, 1, 1, 1, 0], // CliffSouthWest
            [0, 0, 1, 1, 1, 0, 0, 0], // CliffSouthEast
        ];

        var table = new bool[rows.Length, DirectionCount];
        for (int row = 0; row < rows.Length; row++)
        {
            for (int column = 0; column < DirectionCount; column++)
            {
                table[row, column] = rows[row][column] != 0;
            }
        }

        return table;
    }
}
