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
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameRecordingLib.Tests;

/// <summary>Verifies the tile a recording reports for an entity.</summary>
public sealed class EntityFactsTests
{
    /// <summary>The Remnants technician, an infantry unit that occupies one sub-cell.</summary>
    private const int TechnicianDefinitionId = 21;

    /// <summary>
    /// Infantry on any sub-cell around the corner of tile (2,40) stands on that tile, although three of the four
    /// sub-cells lie inside the tiles to the left or above by their pixels.
    /// </summary>
    /// <param name="x">The horizontal position in pixels.</param>
    /// <param name="y">The vertical position in pixels.</param>
    [Theory]
    [InlineData(56, 1272)]
    [InlineData(72, 1272)]
    [InlineData(56, 1288)]
    [InlineData(72, 1288)]
    public void InfantryStandsOnTheTileOfItsNavigationCell(int x, int y)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(TechnicianDefinitionId);
        var technician = new Infantry(FixedVector2.FromPixels(x, y), definition.MaximumHitPoints, ownerId: 1,
            TechnicianDefinitionId, definition.SpriteId);

        Assert.Equal(new Point(2, 40), EntityFacts.Tile(technician));
    }
}
