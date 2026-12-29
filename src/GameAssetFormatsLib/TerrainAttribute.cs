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

namespace GameAssetFormatsLib;

/// <summary>
/// Identifies the terrain behavior assigned to a map cell.
/// </summary>
public enum TerrainAttribute : byte
{
    Open = 0,

    NoGo = 1,
    NoBuild = 2,
    Impassable = 3,
    Trees = 4,
    InfantryOnly = 5,
    Road = 6,
    Swamp = 7,

    ShallowWater = 8,
    MediumWater = 9,
    DeepWater = 10,

    CliffSouth = 11,
    CliffNorth = 12,
    CliffWest = 13,
    CliffEast = 14,
    CliffNorthWest = 15,
    CliffNorthEast = 16,
    CliffSouthWest = 17,
    CliffSouthEast = 18,

    DownhillSouth = 19,
    DownhillNorth = 20,
    DownhillWest = 21,
    DownhillEast = 22,
    DownhillNorthWest = 23,
    DownhillNorthEast = 24,
    DownhillSouthWest = 25,
    DownhillSouthEast = 26,

    DownhillRoadSouth = 27,
    DownhillRoadNorth = 28,
    DownhillRoadWest = 29,
    DownhillRoadEast = 30,
    DownhillRoadNorthWest = 31,
    DownhillRoadNorthEast = 32,
    DownhillRoadSouthWest = 33,
    DownhillRoadSouthEast = 34,

    Underground = 35
}
