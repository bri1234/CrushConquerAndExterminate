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

namespace GameCoreLib.Navigation;

/// <summary>
/// Produces the cells of a map one by one in the order of
/// <see cref="NavigationCandidateCells.CreateSequence(GameMap, Point)"/>, only as far as they are asked for.
/// </summary>
/// <remarks>
/// The order is the squared distance to the requested cell, then the row, then the column. Within one row the cells
/// already come in that order when they alternate outward from the requested column: the column itself, one to the
/// left, one to the right, two to the left, and so on. Merging the rows with a priority queue therefore yields the
/// order without sorting the whole map. A group order needs a few hundred cells; sorting all 28900 cells of a map of
/// 170 by 170 tiles took about 3.5 ms for every group order, however small the group.
/// </remarks>
internal sealed class NavigationCandidateQueue
{
    private readonly int _width;
    private readonly Point _center;

    /// <summary>The farthest column offset from the requested column that can still lie inside the map.</summary>
    private readonly int _maximumOffset;

    /// <summary>The next step of every row: 0 is the requested column, 2k − 1 is k to the left, 2k is k to the right.</summary>
    private readonly int[] _nextSteps;

    /// <summary>The next cell of every row that has one, ordered by distance, row and column.</summary>
    private readonly PriorityQueue<int, (long Distance, int Row, int Column)> _rows = new();

    /// <summary>The cells produced so far, in order.</summary>
    private readonly List<Point> _cells = [];

    /// <summary>
    /// Creates the queue of one map and requested cell.
    /// </summary>
    /// <param name="map">The map defining all candidate cells.</param>
    /// <param name="requestedCell">The cell used for distance sorting; it may lie outside the map.</param>
    internal NavigationCandidateQueue(GameMap map, Point requestedCell)
    {
        ArgumentNullException.ThrowIfNull(map);
        _width = map.WidthInTiles;
        _center = requestedCell;
        _maximumOffset = Math.Max(Math.Abs(requestedCell.X), Math.Abs(_width - 1 - requestedCell.X));
        _nextSteps = new int[map.HeightInTiles];
        for (int row = 0; row < map.HeightInTiles; row++)
        {
            EnqueueNextCell(row);
        }
    }

    /// <summary>
    /// Gets the cell at a position of the order.
    /// </summary>
    /// <param name="index">The non-negative position.</param>
    /// <param name="cell">The cell, when the map has that many cells.</param>
    /// <returns>Whether the map has a cell at that position.</returns>
    internal bool TryGet(int index, out Point cell)
    {
        while (_cells.Count <= index &&
            _rows.TryDequeue(out int row, out (long Distance, int Row, int Column) next))
        {
            _cells.Add(new Point(next.Column, row));
            EnqueueNextCell(row);
        }

        if (index < _cells.Count)
        {
            cell = _cells[index];
            return true;
        }

        cell = default;
        return false;
    }

    /// <summary>
    /// Queues the next cell of a row that lies inside the map, unless the row has none left.
    /// </summary>
    /// <param name="row">The row.</param>
    private void EnqueueNextCell(int row)
    {
        while (true)
        {
            int step = _nextSteps[row]++;
            int offset = step % 2 == 1 ? -(step + 1) / 2 : step / 2;
            if (Math.Abs(offset) > _maximumOffset)
            {
                return;
            }

            int column = _center.X + offset;
            if ((uint)column < (uint)_width)
            {
                long rowOffset = row - (long)_center.Y;
                _rows.Enqueue(row, ((long)offset * offset + rowOffset * rowOffset, row, column));
                return;
            }
        }
    }
}
