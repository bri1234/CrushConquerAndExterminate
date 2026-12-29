/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies base bounds and growth when buildings are added.</summary>
public sealed class BaseRectangleTests
{
    /// <summary>The rectangle of a headquarters at (20, 20).</summary>
    private static readonly BaseRectangle Headquarters = BaseRectangle.Around(new Point(20, 20));

    /// <summary>Starts with the headquarters ± 2 tiles.</summary>
    [Fact]
    public void TheRectangleStartsTwoTilesAroundTheHeadquarters()
    {
        Assert.Equal(new BaseRectangle(18, 18, 22, 22), Headquarters);
        Assert.Equal(new Point(20, 20), Headquarters.Center);
    }

    /// <summary>
    /// Moves an edge to a building ± 2 tiles while the building lies less than eight tiles beyond it,
    /// and ignores a building neither within eight tiles of the rectangle nor within 16 of its center.
    /// </summary>
    /// <param name="column">The building column.</param>
    /// <param name="row">The building row.</param>
    /// <param name="right">The expected right edge.</param>
    /// <param name="bottom">The expected bottom edge.</param>
    [Theory]
    [InlineData(20, 27, 22, 29)]
    [InlineData(29, 20, 31, 22)]
    [InlineData(30, 20, 22, 22)]
    [InlineData(35, 20, 22, 22)]
    [InlineData(40, 20, 22, 22)]
    public void ABuildingNearTheRectangleMovesItsEdge(int column, int row, int right, int bottom)
    {
        Assert.Equal(new BaseRectangle(18, 18, right, bottom), Headquarters.Extend(new Point(column, row)));
    }

    /// <summary>Widens the rectangle by a margin on every side.</summary>
    [Fact]
    public void TheMarginWidensEverySide()
    {
        Assert.True(Headquarters.Contains(new Point(42, 20), 20));
        Assert.False(Headquarters.Contains(new Point(43, 20), 20));
        Assert.True(Headquarters.Contains(new Point(20, -2), 20));
        Assert.False(Headquarters.Contains(new Point(20, -3), 20));
    }
}
