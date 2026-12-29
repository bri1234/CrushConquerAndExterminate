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

namespace GameCoreLib.Production.Prototypes;

/// <summary>Contains the module unlock lists used directly by the runtime.</summary>
/// <remarks>
/// Availability is split across two buildings. Chassis and support modules come from the upgrade
/// level of the vehicle factory, weapons from the faction-wide weapons research level. Both sides
/// are cumulative: a player owns every entry of the lists up to the reached level.
/// </remarks>
internal static class PrototypeUnlockData
{
    /// <summary>Marks a weapon group that one faction cannot build at all.</summary>
    internal const int NotAvailable = -1;

    /// <summary>
    /// Creates the chassis and support modules unlocked at each vehicle-factory upgrade level.
    /// </summary>
    /// <returns>The module indices added at level 0 through 5, in list order.</returns>
    internal static int[][] CreateFactoryUnlocks() =>
    [
        [],
        [38, 33],
        [34, 36],
        [39],
        [40, 37],
        [35],
    ];

    /// <summary>
    /// Creates the weapon modules unlocked at each weapons research level.
    /// </summary>
    /// <returns>The faction triples added at level 0 through 5, in list order. Each triple holds the record index for Remnants, Ashborn, and Mechanoids, or <see cref="NotAvailable"/>.</returns>
    internal static int[][][] CreateWeaponUnlocks() =>
    [
        [],
        [[0, 1, 2], [9, 10, 11]],
        [[18, 19, 20]],
        [[6, 7, 8], [15, 16, 17]],
        [[3, 4, 5], [21, 22, 23]],
        [
            [12, 13, 14],
            [24, 25, 26],
            [27, NotAvailable, NotAvailable],
            [30, NotAvailable, NotAvailable],
        ],
    ];
}
