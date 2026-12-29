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

using GameApp.GameScreen;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies drag-selection screen geometry.
/// </summary>
public sealed class EntitySelectionRectangleTests
{
    /// <summary>
    /// Normalizes an inclusive rectangle regardless of drag direction.
    /// </summary>
    [Fact]
    public void InclusiveBoundsSupportReverseDragDirection()
    {
        Rectangle bounds = EntitySelectionRectangle.CreateInclusiveBounds(
            new Point(20, 30),
            new Point(10, 15));

        Assert.Equal(new Rectangle(10, 15, 11, 16), bounds);
    }

    /// <summary>
    /// Distinguishes small click movement from an intentional drag.
    /// </summary>
    [Theory]
    [InlineData(3, 3, false)]
    [InlineData(4, 0, true)]
    [InlineData(0, -4, true)]
    public void DragThresholdUsesEitherAxis(int deltaX, int deltaY, bool expected)
    {
        bool actual = EntitySelectionRectangle.IsDrag(
            new Point(10, 10),
            new Point(10 + deltaX, 10 + deltaY));

        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// Keeps drag endpoints inside the map viewport.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 10, 20)]
    [InlineData(200, 200, 109, 69)]
    [InlineData(30, 40, 30, 40)]
    public void ClampToBoundsUsesInclusiveViewportInterior(
        int x,
        int y,
        int expectedX,
        int expectedY)
    {
        Point actual = EntitySelectionRectangle.ClampToBounds(
            new Point(x, y),
            new Rectangle(10, 20, 100, 50));

        Assert.Equal(new Point(expectedX, expectedY), actual);
    }
}
