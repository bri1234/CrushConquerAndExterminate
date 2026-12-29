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

using GameApp.BuildingInteraction;
using GameCoreLib.Buildings;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies building-aware tile and half-tile anchor alignment.
/// </summary>
public sealed class BuildingPlacementGridTests
{
    /// <summary>
    /// Keeps both axes on tile boundaries for an even-by-even footprint.
    /// </summary>
    [Fact]
    public void EvenFootprintUsesTileBoundaryAnchor()
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(86).Footprint;

        var position = BuildingPlacementGrid.Snap(77, 109, 640, 480, footprint);

        Assert.Equal(Fixed64.FromInt32(64), position.X);
        Assert.Equal(Fixed64.FromInt32(96), position.Y);
    }

    /// <summary>
    /// Places both axes at the tile center for an odd-by-odd footprint.
    /// </summary>
    [Fact]
    public void OddFootprintUsesHalfTileAnchor()
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(83).Footprint;

        var position = BuildingPlacementGrid.Snap(77, 109, 640, 480, footprint);

        Assert.Equal(Fixed64.FromInt32(80), position.X);
        Assert.Equal(Fixed64.FromInt32(112), position.Y);
    }

    /// <summary>
    /// Aligns each axis independently for an even-by-odd footprint.
    /// </summary>
    [Fact]
    public void MixedFootprintUsesIndependentAxisAlignment()
    {
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(80).Footprint;

        var position = BuildingPlacementGrid.Snap(77, 109, 640, 480, footprint);

        Assert.Equal(Fixed64.FromInt32(64), position.X);
        Assert.Equal(Fixed64.FromInt32(112), position.Y);
    }
}
