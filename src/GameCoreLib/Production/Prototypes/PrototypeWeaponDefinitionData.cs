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

/// <summary>
/// Contains the upper-assembly identities in module-table order.
/// </summary>
internal static class PrototypeWeaponDefinitionData
{
    /// <summary>Creates all upper-assembly definitions.</summary>
    /// <returns>The definitions ordered by weapon index.</returns>
    internal static PrototypeWeaponDefinition[] Create() =>
    [
        // Small APC
        new(0, PrototypeWeaponRole.Transport, spriteId: 203,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105,
            transportCapacity: 5),
        new(1, PrototypeWeaponRole.Transport, spriteId: 53,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105,
            transportCapacity: 5),
        new(2, PrototypeWeaponRole.Transport, spriteId: 131,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105,
            transportCapacity: 5),
        // Large APC
        new(3, PrototypeWeaponRole.Transport, spriteId: 199,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105,
            transportCapacity: 10),
        new(4, PrototypeWeaponRole.Transport, spriteId: 50,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105,
            transportCapacity: 10),
        new(5, PrototypeWeaponRole.Transport, spriteId: 127,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105,
            transportCapacity: 10),
        // Repair
        new(6, PrototypeWeaponRole.Repair, spriteId: 202,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        new(7, PrototypeWeaponRole.Repair, spriteId: 52,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        new(8, PrototypeWeaponRole.Repair, spriteId: 130,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        // Radar
        new(9, PrototypeWeaponRole.Radar, spriteId: 201,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        new(10, PrototypeWeaponRole.Radar, spriteId: 51,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        new(11, PrototypeWeaponRole.Radar, spriteId: 129,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        // Artillery
        new(12, PrototypeWeaponRole.Weapon, spriteId: 197,
            maximumRangeInPixels: 384, rawFireDelay: 905, rawReloadTime: 905,
            minimumRangeInPixels: 224, weaponId: 72),
        new(13, PrototypeWeaponRole.Weapon, spriteId: 48,
            maximumRangeInPixels: 384, rawFireDelay: 905, rawReloadTime: 905,
            minimumRangeInPixels: 224, weaponId: 73),
        new(14, PrototypeWeaponRole.Weapon, spriteId: 125,
            maximumRangeInPixels: 384, rawFireDelay: 905, rawReloadTime: 905,
            minimumRangeInPixels: 224, weaponId: 74),
        // Anti-Aircraft
        new(15, PrototypeWeaponRole.Weapon, spriteId: 196,
            maximumRangeInPixels: 320, rawFireDelay: 105, rawReloadTime: 105,
            minimumRangeInPixels: 96, weaponId: 75),
        new(16, PrototypeWeaponRole.Weapon, spriteId: 46,
            maximumRangeInPixels: 320, rawFireDelay: 105, rawReloadTime: 105,
            minimumRangeInPixels: 96, weaponId: 76),
        new(17, PrototypeWeaponRole.Weapon, spriteId: 124,
            maximumRangeInPixels: 320, rawFireDelay: 105, rawReloadTime: 105,
            minimumRangeInPixels: 96, weaponId: 77),
        // Plasma
        new(18, PrototypeWeaponRole.Weapon, spriteId: 200,
            maximumRangeInPixels: 288, rawFireDelay: 105, rawReloadTime: 105, weaponId: 78),
        new(19, PrototypeWeaponRole.Weapon, spriteId: 45,
            maximumRangeInPixels: 80, rawFireDelay: 200, rawReloadTime: 200, weaponId: 79),
        new(20, PrototypeWeaponRole.Weapon, spriteId: 126,
            maximumRangeInPixels: 288, rawFireDelay: 105, rawReloadTime: 105, weaponId: 80),
        // Stealth, Spirit Arrow, Laser
        new(21, PrototypeWeaponRole.Jammer, spriteId: 206,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        new(22, PrototypeWeaponRole.Weapon, spriteId: 47,
            maximumRangeInPixels: 256, rawFireDelay: 5, rawReloadTime: 150,
            shotsPerVolley: 5, weaponId: 82),
        new(23, PrototypeWeaponRole.Weapon, spriteId: 128,
            maximumRangeInPixels: 256, rawFireDelay: 105, rawReloadTime: 105, weaponId: 83),
        // EMP, Frenzy, Shield Generator
        new(24, PrototypeWeaponRole.Weapon, spriteId: 198,
            maximumRangeInPixels: 320, rawFireDelay: 1, rawReloadTime: 180, weaponId: 84),
        new(25, PrototypeWeaponRole.Berserker, spriteId: 49,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        new(26, PrototypeWeaponRole.Shield, spriteId: 132,
            maximumRangeInPixels: 32, rawFireDelay: 105, rawReloadTime: 105),
        // Sonic Boom
        new(27, PrototypeWeaponRole.Weapon, spriteId: 204,
            maximumRangeInPixels: 320, rawFireDelay: 1, rawReloadTime: 180, weaponId: 87),
        new(28, PrototypeWeaponRole.Weapon, spriteId: 204,
            maximumRangeInPixels: 320, rawFireDelay: 1, rawReloadTime: 180, weaponId: 87),
        new(29, PrototypeWeaponRole.Weapon, spriteId: 204,
            maximumRangeInPixels: 320, rawFireDelay: 1, rawReloadTime: 180, weaponId: 87),
        // LTA
        new(30, PrototypeWeaponRole.Weapon, spriteId: 205,
            maximumRangeInPixels: 384, rawFireDelay: 1, rawReloadTime: 600, weaponId: 88),
        new(31, PrototypeWeaponRole.Weapon, spriteId: 205,
            maximumRangeInPixels: 384, rawFireDelay: 1, rawReloadTime: 600, weaponId: 88),
        new(32, PrototypeWeaponRole.Weapon, spriteId: 205,
            maximumRangeInPixels: 384, rawFireDelay: 1, rawReloadTime: 600, weaponId: 88),
    ];
}
