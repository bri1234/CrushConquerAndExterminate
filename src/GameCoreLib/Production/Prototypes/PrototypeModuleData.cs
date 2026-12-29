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

/// <summary>Contains the modular-vehicle module table used directly by the runtime.</summary>
internal static class PrototypeModuleData
{
    /// <summary>Creates all module-table records.</summary>
    /// <returns>The records ordered by their table index.</returns>
    internal static PrototypeModule[] Create() =>
    [
        new(0, PrototypeModuleKind.Weapon, "Small APC", 5, 200, 10, 58, 0, 1),
        new(1, PrototypeModuleKind.Weapon, "Small APC", 5, 200, 10, 58, 0, 1),
        new(2, PrototypeModuleKind.Weapon, "Small APC", 5, 200, 10, 58, 0, 1),
        new(3, PrototypeModuleKind.Weapon, "Large APC", 10, 400, 15, 59, 0, 1),
        new(4, PrototypeModuleKind.Weapon, "Large APC", 10, 400, 15, 59, 0, 1),
        new(5, PrototypeModuleKind.Weapon, "Large APC", 10, 400, 15, 59, 0, 1),
        new(6, PrototypeModuleKind.Weapon, "Repair", 7, 1500, 40, 60, 0, 1),
        new(7, PrototypeModuleKind.Weapon, "Repair", 7, 1500, 40, 60, 0, 1),
        new(8, PrototypeModuleKind.Weapon, "Repair", 7, 1500, 40, 60, 0, 1),
        new(9, PrototypeModuleKind.Weapon, "Radar", 3, 200, 10, 61, 0, 1),
        new(10, PrototypeModuleKind.Weapon, "Radar", 3, 200, 10, 61, 0, 1),
        new(11, PrototypeModuleKind.Weapon, "Radar", 3, 200, 10, 61, 0, 1),
        new(12, PrototypeModuleKind.Weapon, "Artillery", 10, 3000, 90, 62, 0, 1),
        new(13, PrototypeModuleKind.Weapon, "Artillery", 10, 3000, 90, 62, 0, 1),
        new(14, PrototypeModuleKind.Weapon, "Artillery", 10, 3000, 90, 62, 0, 1),
        new(15, PrototypeModuleKind.Weapon, "Anti-Aircraft", 6, 1000, 30, 63, 0, 1),
        new(16, PrototypeModuleKind.Weapon, "Anti-Aircraft", 6, 1000, 30, 63, 0, 1),
        new(17, PrototypeModuleKind.Weapon, "Anti-Aircraft", 6, 1000, 30, 63, 0, 1),
        new(18, PrototypeModuleKind.Weapon, "Plasma Turret", 5, 1000, 45, 64, 0, 1),
        new(19, PrototypeModuleKind.Weapon, "Acid Turret", 5, 1000, 45, 64, 0, 1),
        new(20, PrototypeModuleKind.Weapon, "Flame Turret", 5, 1000, 45, 64, 0, 1),
        new(21, PrototypeModuleKind.Weapon, "Stealth Turret", 8, 700, 50, 65, 0, 1),
        new(22, PrototypeModuleKind.Weapon, "Spirit Arrow Turret", 8, 700, 50, 65, 0, 1),
        new(23, PrototypeModuleKind.Weapon, "Laser Turret", 8, 700, 50, 65, 0, 1),
        new(24, PrototypeModuleKind.Weapon, "EMP Generator", 8, 800, 60, 66, 0, 1),
        new(25, PrototypeModuleKind.Weapon, "Frenzy", 8, 800, 60, 66, 0, 1),
        new(26, PrototypeModuleKind.Weapon, "Shield Generator", 8, 800, 60, 66, 0, 1),
        new(27, PrototypeModuleKind.Weapon, "Sonic Boom", 8, 800, 60, 67, 0, 1),
        new(28, PrototypeModuleKind.Weapon, "Sonic Boom", 8, 800, 60, 67, 0, 1),
        new(29, PrototypeModuleKind.Weapon, "Sonic Boom", 8, 800, 60, 67, 0, 1),
        new(30, PrototypeModuleKind.Weapon, "LTA", 10, 1500, 90, 68, 0, 1),
        new(31, PrototypeModuleKind.Weapon, "LTA", 10, 1500, 90, 68, 0, 1),
        new(32, PrototypeModuleKind.Weapon, "LTA", 10, 1500, 90, 68, 0, 1),
        new(33, PrototypeModuleKind.Support, "Speed", 1, 100, 5, 72, 0x4000, 5),
        new(34, PrototypeModuleKind.Support, "Armor", 1, 200, 5, 73, 0x2000, 5),
        new(35, PrototypeModuleKind.Support, "Self Repair", 2, 750, 10, 74, 0x1000, 5),
        new(36, PrototypeModuleKind.Support, "Radar Jam", 1, 200, 5, 75, 0x0800, 5),
        new(37, PrototypeModuleKind.Support, "Destruct", 2, 500, 10, 76, 0x0400, 5),
        new(38, PrototypeModuleKind.Chassis, "Small", 5, 300, 10, 69, 0, 1),
        new(39, PrototypeModuleKind.Chassis, "Medium", 7, 700, 20, 70, 0, 1),
        new(40, PrototypeModuleKind.Chassis, "Large", 10, 1000, 30, 71, 0, 1),
    ];
}
