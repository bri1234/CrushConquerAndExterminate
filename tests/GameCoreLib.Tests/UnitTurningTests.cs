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

using GameCoreLib.Navigation;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the deterministic body-rotation rules of mobile entities.
/// </summary>
public sealed class UnitTurningTests
{
    /// <summary>
    /// Rotates along the shorter arc across the angle wrap-around.
    /// </summary>
    /// <param name="current">The current clockwise angle.</param>
    /// <param name="target">The requested clockwise angle.</param>
    /// <param name="expectedDifference">The expected signed rotation.</param>
    [Theory]
    [InlineData(0x00, 0x10, 16)]
    [InlineData(0x10, 0x00, -16)]
    [InlineData(0xF0, 0x10, 32)]
    [InlineData(0x10, 0xF0, -32)]
    [InlineData(0x00, 0x80, 128)]
    [InlineData(0x80, 0x00, 128)]
    [InlineData(0x40, 0x40, 0)]
    public void SignedDifferenceUsesTheShorterArc(int current, int target, int expectedDifference)
    {
        int difference = UnitTurning.GetSignedDifference((byte)current, (byte)target);

        Assert.Equal(expectedDifference, difference);
    }

    /// <summary>
    /// Limits one rotation step to the available rotation and never overshoots.
    /// </summary>
    [Fact]
    public void StepTowardClampsToTheAvailableRotation()
    {
        Assert.Equal(0x0A, UnitTurning.StepToward(0x00, 0x80, 10));
        Assert.Equal(0xF6, UnitTurning.StepToward(0x00, 0x90, 10));
        Assert.Equal(0x80, UnitTurning.StepToward(0x7C, 0x80, 10));
        Assert.Equal(0x04, UnitTurning.StepToward(0xFA, 0x04, 10));
    }

    /// <summary>
    /// Derives the rotation of a unit from its movement speed.
    /// </summary>
    [Fact]
    public void RotationFollowsTheMovementSpeed()
    {
        int fast = UnitTurning.GetAnglePerTick(UnitDefinitionCatalog.Get(51));
        int medium = UnitTurning.GetAnglePerTick(UnitDefinitionCatalog.Get(54));
        int slow = UnitTurning.GetAnglePerTick(UnitDefinitionCatalog.Get(48));

        Assert.Equal(100, UnitDefinitionCatalog.Get(51).MovementSpeed);
        Assert.Equal(50, UnitDefinitionCatalog.Get(54).MovementSpeed);
        Assert.Equal(20, UnitDefinitionCatalog.Get(48).MovementSpeed);
        Assert.Equal(20, fast);
        Assert.Equal(10, medium);
        Assert.Equal(4, slow);
    }

    /// <summary>
    /// Keeps every unit rotating even at the slowest supported movement speed.
    /// </summary>
    [Fact]
    public void RotationStaysPositiveForEveryUnit()
    {
        Assert.All(
            UnitDefinitionCatalog.All,
            definition => Assert.True(UnitTurning.GetAnglePerTick(definition) > 0));
    }
}
