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
using GameCoreLib.Navigation;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the lazy order of the formation candidates.</summary>
public sealed class NavigationCandidateQueueTests
{
    /// <summary>
    /// The queue yields every cell of the map in exactly the order of the sorted sequence, for a requested cell in the
    /// middle, on an edge, in a corner and outside the map.
    /// </summary>
    /// <param name="column">The requested column.</param>
    /// <param name="row">The requested row.</param>
    [Theory]
    [InlineData(11, 8)]
    [InlineData(0, 8)]
    [InlineData(22, 16)]
    [InlineData(0, 0)]
    [InlineData(-5, 3)]
    [InlineData(30, -4)]
    public void QueueYieldsTheSortedSequence(int column, int row)
    {
        var map = new GameMap(23, 17);
        var requested = new Point(column, row);
        Point[] sorted = NavigationCandidateCells.CreateSequence(map, requested);
        var queue = new NavigationCandidateQueue(map, requested);

        var lazy = new List<Point>();
        while (queue.TryGet(lazy.Count, out Point cell))
        {
            lazy.Add(cell);
        }

        Assert.Equal(sorted, lazy);
        Assert.True(queue.TryGet(5, out Point again));
        Assert.Equal(sorted[5], again);
    }
}
