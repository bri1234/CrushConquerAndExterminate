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

/// <summary>
/// Contains the producible unit values used directly by the runtime.
/// </summary>
/// <remarks>
/// The nine prototype chassis 133 to 141 are ordinary vehicles at runtime. Whether they attack or
/// repair depends on their mounted weapon module, which the configuration word of the instance
/// carries, so the chassis itself declares neither ability.
/// </remarks>
internal static class UnitDefinitionData
{
    /// <summary>Creates all regularly producible unit definitions.</summary>
    /// <returns>The definitions ordered by their stable identifiers.</returns>
    internal static UnitDefinition[] Create() =>
    [
        new(6, 212, 450, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(6), true, false, 1),
        new(7, 60, 450, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(7), true, false, 1),
        new(8, 138, 1200, ProductionProductKind.Infantry, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(8), true, false, 1),
        new(9, 211, 450, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(9), true, false, 1),
        new(10, 59, 450, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(10), true, false, 1),
        new(11, 137, 1200, ProductionProductKind.Infantry, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(11), true, false, 1),
        new(12, 210, 450, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(12), true, false, 1),
        new(13, 58, 450, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(13), true, false, 1),
        new(14, 136, 1200, ProductionProductKind.Infantry, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(14), true, false, 1),
        new(15, 214, 450, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(15), true, false, 1),
        new(16, 62, 450, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(16), true, false, 1),
        new(17, 140, 1200, ProductionProductKind.Infantry, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(17), true, false, 1),
        new(18, 215, 550, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(18), true, false, 1),
        new(19, 63, 550, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(19), true, false, 1),
        new(20, 141, 1250, ProductionProductKind.Infantry, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(20), true, false, 1),
        new(21, 216, 500, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(21), false, true, 1),
        new(22, 64, 500, ProductionProductKind.Infantry, 45, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(22), false, true, 1),
        new(23, 142, 700, ProductionProductKind.Infantry, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(23), false, true, 1),
        new(24, 213, 450, ProductionProductKind.Infantry, 50, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(24), true, false, 1),
        new(25, 61, 450, ProductionProductKind.Infantry, 50, UnitMovementType.Troop, 5, UnitFootprintResolver.Resolve(25), true, false, 1),
        new(26, 139, 750, ProductionProductKind.Infantry, 50, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(26), true, false, 1),
        new(42, 237, 10000, ProductionProductKind.Vehicle, 25, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(42), false, false, 10),
        new(43, 84, 10000, ProductionProductKind.Vehicle, 25, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(43), false, false, 10),
        new(44, 160, 10000, ProductionProductKind.Vehicle, 25, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(44), false, false, 10),
        new(45, 236, 5000, ProductionProductKind.Vehicle, 30, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(45), false, false, 10),
        new(46, 83, 5000, ProductionProductKind.Vehicle, 30, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(46), false, false, 10),
        new(47, 159, 5000, ProductionProductKind.Vehicle, 30, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(47), false, false, 10),
        new(48, 241, 10000, ProductionProductKind.Vehicle, 20, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(48), false, false, 5),
        new(49, 88, 10000, ProductionProductKind.Vehicle, 20, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(49), false, false, 5),
        new(50, 166, 10000, ProductionProductKind.Vehicle, 20, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(50), false, false, 5),
        new(51, 230, 750, ProductionProductKind.Vehicle, 100, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(51), true, false, 3),
        new(52, 226, 1500, ProductionProductKind.Vehicle, 70, UnitMovementType.Amphibious, 3, UnitFootprintResolver.Resolve(52), true, false, 5, secondarySpriteId: 239),
        new(53, 228, 1250, ProductionProductKind.Vehicle, 75, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(53), true, false, 4, secondarySpriteId: 242),
        new(54, 227, 2000, ProductionProductKind.Vehicle, 50, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(54), true, false, 5, secondarySpriteId: 240),
        new(55, 225, 2500, ProductionProductKind.Vehicle, 40, UnitMovementType.Amphibious, 3, UnitFootprintResolver.Resolve(55), true, false, 8, secondarySpriteId: 238),
        new(56, 229, 3000, ProductionProductKind.Vehicle, 35, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(56), true, false, 10, secondarySpriteId: 243),
        new(57, 235, 3500, ProductionProductKind.Vehicle, 35, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(57), true, false, 10, secondarySpriteId: 248),
        new(58, 76, 750, ProductionProductKind.Vehicle, 100, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(58), true, false, 3),
        new(59, 85, 1250, ProductionProductKind.Vehicle, 75, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(59), true, false, 4),
        new(60, 73, 1500, ProductionProductKind.Vehicle, 70, UnitMovementType.Amphibious, 3, UnitFootprintResolver.Resolve(60), true, false, 5, secondarySpriteId: 86),
        new(61, 81, 2000, ProductionProductKind.Vehicle, 50, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(61), true, false, 5, secondarySpriteId: 93),
        new(62, 74, 2500, ProductionProductKind.Vehicle, 40, UnitMovementType.Amphibious, 3, UnitFootprintResolver.Resolve(62), true, false, 8, secondarySpriteId: 87),
        new(63, 82, 3000, ProductionProductKind.Vehicle, 35, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(63), true, false, 10, secondarySpriteId: 94),
        new(64, 75, 3500, ProductionProductKind.Vehicle, 35, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(64), true, false, 10),
        new(65, 161, 750, ProductionProductKind.Vehicle, 100, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(65), true, false, 3),
        new(66, 163, 1250, ProductionProductKind.Vehicle, 75, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(66), true, false, 4, secondarySpriteId: 174),
        new(67, 153, 1500, ProductionProductKind.Vehicle, 70, UnitMovementType.Amphibious, 3, UnitFootprintResolver.Resolve(67), true, false, 5, secondarySpriteId: 167),
        new(68, 165, 2000, ProductionProductKind.Vehicle, 50, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(68), true, false, 5, secondarySpriteId: 175),
        new(69, 152, 2500, ProductionProductKind.Vehicle, 40, UnitMovementType.Amphibious, 3, UnitFootprintResolver.Resolve(69), true, false, 8, secondarySpriteId: 164, secondarySpriteBehindPrimary: true),
        new(70, 154, 3000, ProductionProductKind.Vehicle, 35, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(70), true, false, 10, secondarySpriteId: 168),
        new(71, 162, 3500, ProductionProductKind.Vehicle, 35, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(71), true, false, 10, secondarySpriteId: 173),
        new(124, 180, 1000, ProductionProductKind.Aircraft, 120, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(124), true, false, 1000),
        new(125, 28, 1000, ProductionProductKind.Aircraft, 120, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(125), true, false, 1000, secondarySpriteId: 29),
        new(126, 108, 1000, ProductionProductKind.Aircraft, 120, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(126), true, false, 1000),
        new(127, 178, 1500, ProductionProductKind.Aircraft, 90, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(127), true, false, 1000),
        new(128, 26, 1500, ProductionProductKind.Aircraft, 90, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(128), true, false, 1000),
        new(129, 106, 1500, ProductionProductKind.Aircraft, 90, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(129), true, false, 1000),
        new(130, 181, 2500, ProductionProductKind.Aircraft, 70, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(130), false, false, 2000, transportCapacity: 10),
        new(131, 30, 2500, ProductionProductKind.Aircraft, 70, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(131), false, false, 2000, transportCapacity: 10),
        new(132, 109, 2500, ProductionProductKind.Aircraft, 70, UnitMovementType.Air, 7, UnitFootprintResolver.Resolve(132), false, false, 2000, transportCapacity: 10),
        new(133, 195, 1500, ProductionProductKind.Vehicle, 60, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(133), false, false, 5),
        new(134, 44, 1500, ProductionProductKind.Vehicle, 60, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(134), false, false, 5),
        new(135, 123, 1500, ProductionProductKind.Vehicle, 60, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(135), false, false, 5),
        new(136, 194, 2000, ProductionProductKind.Vehicle, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(136), false, false, 7),
        new(137, 43, 2000, ProductionProductKind.Vehicle, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(137), false, false, 7),
        new(138, 122, 2000, ProductionProductKind.Vehicle, 45, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(138), false, false, 7),
        new(139, 193, 2500, ProductionProductKind.Vehicle, 30, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(139), false, false, 10),
        new(140, 42, 2500, ProductionProductKind.Vehicle, 30, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(140), false, false, 10),
        new(141, 121, 2500, ProductionProductKind.Vehicle, 30, UnitMovementType.Ground, 1, UnitFootprintResolver.Resolve(141), false, false, 10),
    ];
}
