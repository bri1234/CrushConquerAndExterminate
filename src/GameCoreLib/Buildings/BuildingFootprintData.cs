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

namespace GameCoreLib.Buildings;

/// <summary>
/// Contains the building footprint values used directly by the runtime.
/// </summary>
internal static class BuildingFootprintData
{
    /// <summary>Creates the building footprints keyed by stable definition identifier.</summary>
    /// <returns>The complete runtime footprint dictionary.</returns>
    internal static IReadOnlyDictionary<int, BuildingFootprint> Create() =>
        new Dictionary<int, BuildingFootprint>
        {
            [72] = new(-2, -2, 4, 5, 0x00FF0000U),
            [73] = new(-2, -2, 5, 4, 0x07FFF000U),
            [74] = new(-2, -2, 4, 4, 0x0FFF0000U),
            [75] = new(-1, 0, 3, 3, 0xFC000000U),
            [76] = new(-1, -2, 3, 4, 0xFF800000U),
            [77] = new(-1, -2, 3, 5, 0x03F00000U),
            [78] = new(-2, -1, 4, 5, 0x0FF00000U),
            [79] = new(-2, -1, 4, 5, 0xFFF00000U),
            [80] = new(-2, -1, 4, 5, 0xFFF00000U),
            [81] = new(-1, -2, 3, 4, 0x1FF00000U),
            [82] = new(-1, -1, 3, 3, 0xFF800000U),
            [83] = new(-1, -1, 3, 3, 0xFF800000U),
            [84] = new(-2, 0, 4, 3, 0xFF000000U),
            [85] = new(-1, -1, 3, 4, 0xFF800000U),
            [86] = new(-2, -2, 4, 4, 0x0FF00000U),
            [87] = new(-1, 0, 3, 2, 0xE0000000U),
            [88] = new(-1, -2, 3, 4, 0x5F800000U),
            [89] = new(-1, 0, 3, 2, 0xE0000000U),
            [90] = new(-1, -1, 3, 3, 0xFF800000U),
            [91] = new(-1, -2, 3, 4, 0x5FF00000U),
            [92] = new(-1, -1, 3, 3, 0xFF800000U),
            [93] = new(-1, -1, 2, 2, 0xF0000000U),
            [94] = new(-1, -1, 2, 2, 0xF0000000U),
            [95] = new(-1, -1, 2, 2, 0xF0000000U),
            [96] = new(-1, -1, 4, 5, 0xFFF00000U),
            [97] = new(-2, -1, 4, 5, 0xFFF00000U),
            [98] = new(-2, -1, 4, 5, 0xFFF00000U),
            [99] = new(-1, -1, 3, 3, 0x1F800000U),
            [100] = new(-1, -1, 3, 3, 0xFF800000U),
            [101] = new(-1, -1, 3, 3, 0xFF800000U),
            [102] = new(-1, -2, 3, 5, 0x1FF00000U),
            [103] = new(-1, -1, 2, 2, 0xF0000000U),
            [104] = new(-1, -1, 2, 2, 0xF0000000U),
            [105] = new(-1, -1, 2, 2, 0xF0000000U),
            [106] = new(-1, -1, 2, 2, 0xF0000000U),
            [107] = new(-1, -1, 2, 2, 0xF0000000U),
            [108] = new(-1, -1, 2, 2, 0xF0000000U),
            [109] = new(-1, -1, 2, 2, 0xF0000000U),
            [110] = new(-1, -1, 2, 2, 0xF0000000U),
            [111] = new(-1, -1, 2, 2, 0xF0000000U),
            [112] = new(-1, -1, 2, 2, 0xF0000000U),
            [113] = new(-1, -1, 2, 2, 0xF0000000U),
            [114] = new(-1, -1, 2, 2, 0xF0000000U),
            [115] = new(0, 0, 1, 1, 0x80000000U),
            [116] = new(0, 0, 1, 1, 0x80000000U),
            [117] = new(0, 0, 1, 1, 0x80000000U),
            [118] = new(0, 0, 1, 1, 0x80000000U),
            [119] = new(0, 0, 1, 1, 0x80000000U),
            [120] = new(0, 0, 1, 1, 0x80000000U),
        };
}
