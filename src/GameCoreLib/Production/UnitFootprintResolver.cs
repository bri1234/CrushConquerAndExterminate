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


namespace GameCoreLib.Production;

/// <summary>Resolves navigation footprints from the entity collision classes.</summary>
internal static class UnitFootprintResolver
{
    /// <summary>Gets the navigation footprint of one entity definition.</summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <returns>The occupied tile area and its granularity.</returns>
    internal static UnitFootprint Resolve(int definitionId)
    {
        return definitionId switch
        {
            // Collision class 0: human infantry and prisoners share a tile.
            6 or 7 or 9 or 10 or 12 or 13 or 15 or 16 or 18 or 19 or 21 or 22 or 24 or 25 or
            28 or 29 => new UnitFootprint(1, UnitFootprintKind.SubCell),

            // Collision class 2: mobile buildings and the heaviest units and creatures.
            (>= 42 and <= 47) or 55 or 56 or 57 or 62 or 63 or 64 or (>= 69 and <= 71) =>
                new UnitFootprint(2, UnitFootprintKind.Tile),

            // Aircraft and prototype vehicles, sized by their sprite collision extents.
            132 => new UnitFootprint(4, UnitFootprintKind.Tile),
            >= 129 and <= 131 => new UnitFootprint(3, UnitFootprintKind.Tile),
            124 or 125 or 127 or 128 or (>= 136 and <= 141) =>
                new UnitFootprint(2, UnitFootprintKind.Tile),

            // Collision class 1, including robot infantry, which never shares a tile.
            _ => new UnitFootprint(1, UnitFootprintKind.Tile),
        };
    }
}
