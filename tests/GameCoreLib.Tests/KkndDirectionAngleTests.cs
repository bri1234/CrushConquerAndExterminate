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

using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic vector-to-angle conversion for mobile-unit facing.
/// </summary>
public sealed class KkndDirectionAngleTests
{
    /// <summary>
    /// Uses the actual vector angle instead of treating every quadrant as diagonal.
    /// </summary>
    [Fact]
    public void NearHorizontalAndVerticalVectorsUseCardinalAngles()
    {
        Assert.Equal(0x40, KkndDirectionAngle.FromVector(100, -1, fallback: 0));
        Assert.Equal(0x00, KkndDirectionAngle.FromVector(1, -100, fallback: 0x40));
        Assert.Equal(0xC0, KkndDirectionAngle.FromVector(-100, 1, fallback: 0));
        Assert.Equal(0x80, KkndDirectionAngle.FromVector(-1, 100, fallback: 0));
    }

    /// <summary>Retains the 256-step precision between canonical sprite angles.</summary>
    [Fact]
    public void IntermediateVectorsUseOriginalAngles()
    {
        Assert.Equal(0x0F, KkndDirectionAngle.FromVector(38, -92, fallback: 0));
        Assert.Equal(0x4F, KkndDirectionAngle.FromVector(92, 38, fallback: 0));
        Assert.Equal(0xB1, KkndDirectionAngle.FromVector(-92, 38, fallback: 0));
        Assert.Equal(0xF0, KkndDirectionAngle.FromVector(-38, -92, fallback: 0));
    }

    /// <summary>
    /// Reproduces the exact approach-to-dock angles of the Power Unit and Drill Rig.
    /// </summary>
    [Fact]
    public void TankerDockingVectorsUseOriginalAngles()
    {
        Assert.Equal(0x13, KkndDirectionAngle.FromVector(22, -42, fallback: 0));
        Assert.Equal(0x2A, KkndDirectionAngle.FromVector(34, -21, fallback: 0));
    }

    /// <summary>Applies the explicit rounding boundaries for sixteen and eight directions.</summary>
    [Fact]
    public void DirectionConversionsRoundAtOriginalBoundaries()
    {
        Assert.Equal(0, KkndDirectionAngle.ToSixteenDirection(0x07));
        Assert.Equal(1, KkndDirectionAngle.ToSixteenDirection(0x08));
        Assert.Equal(0, KkndDirectionAngle.ToSixteenDirection(0xF8));
        Assert.Equal(0, KkndDirectionAngle.ToEightDirection(0x0F));
        Assert.Equal(1, KkndDirectionAngle.ToEightDirection(0x10));
        Assert.Equal(0, KkndDirectionAngle.ToEightDirection(0xF0));
    }

    /// <summary>
    /// Retains the previous angle when movement has no direction.
    /// </summary>
    [Fact]
    public void ZeroVectorRetainsFallbackAngle()
    {
        Assert.Equal(0xA0, KkndDirectionAngle.FromVector(0, 0, fallback: 0xA0));
    }
}
