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
/// Contains the compiled door offsets of every building that has one.
/// </summary>
internal static class BuildingDoorData
{
    /// <summary>Creates all door rows.</summary>
    /// <returns>The rows ordered by building definition identifier.</returns>
    internal static (int DefinitionId, int XInPixels, int YInPixels)[] Create() =>
    [
        (72, 0, 35),  // Outpost, sprite 188
        (75, -35, 32),  // Barracks, sprite 183
        (76, -36, 29),  // Warrior Hall, sprite 32
        (77, -15, 27),  // Microunit Factory, sprite 111
        (78, -24, 35),  // Machine Shop, sprite 187
        (79, -35, 35),  // Beast Enclosure, sprite 36
        (80, -27, 16),  // Macrounit Factory, sprite 115
        (81, -28, 30),  // Armoury, sprite 182
        (84, -15, 22),  // Power Station, sprite 189
        (85, -7, 46),  // Power Plant, sprite 38
        (87, -20, 12),  // sprite 186
        (88, -32, 29),  // sprite 35
        (90, -26, 21),  // Thermal Exchanger, sprite 185
        (93, 1, 22),  // Solar Collector, sprite 184
        (96, 52, 31),  // Repair Bay, sprite 190
        (99, 1, 41),  // Research Lab, sprite 191
        (102, -15, 38),  // Blood Altar, sprite 23
    ];
}
