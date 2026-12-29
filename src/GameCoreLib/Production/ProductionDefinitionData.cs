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

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Production;

/// <summary>
/// Contains the production values used directly by the runtime.
/// </summary>
internal static class ProductionDefinitionData
{
    /// <summary>Creates all regular producible unit and building definitions.</summary>
    /// <returns>The definitions ordered by their stable identifiers.</returns>
    internal static ProductionDefinition[] Create() =>
    [
        new(6, GameSpriteFaction.Remnants, ProductionProductKind.Infantry, 12, 100, 10, 75, 0),
        new(7, GameSpriteFaction.Ashborn, ProductionProductKind.Infantry, 12, 100, 10, 76, 0),
        new(8, GameSpriteFaction.Mechanoids, ProductionProductKind.Infantry, 12, 250, 15, 77, 0),
        new(9, GameSpriteFaction.Remnants, ProductionProductKind.Infantry, 13, 125, 14, 75, 1),
        new(10, GameSpriteFaction.Ashborn, ProductionProductKind.Infantry, 13, 125, 14, 76, 1),
        new(11, GameSpriteFaction.Mechanoids, ProductionProductKind.Infantry, 13, 300, 20, 77, 1),
        new(12, GameSpriteFaction.Remnants, ProductionProductKind.Infantry, 14, 200, 14, 75, 2),
        new(13, GameSpriteFaction.Ashborn, ProductionProductKind.Infantry, 14, 200, 14, 76, 2),
        new(14, GameSpriteFaction.Mechanoids, ProductionProductKind.Infantry, 14, 450, 20, 77, 2),
        new(15, GameSpriteFaction.Remnants, ProductionProductKind.Infantry, 15, 200, 18, 75, 3),
        new(16, GameSpriteFaction.Ashborn, ProductionProductKind.Infantry, 15, 200, 18, 76, 3),
        new(17, GameSpriteFaction.Mechanoids, ProductionProductKind.Infantry, 15, 450, 25, 77, 3),
        new(18, GameSpriteFaction.Remnants, ProductionProductKind.Infantry, 16, 250, 22, 75, 5),
        new(19, GameSpriteFaction.Ashborn, ProductionProductKind.Infantry, 16, 250, 22, 76, 5),
        new(20, GameSpriteFaction.Mechanoids, ProductionProductKind.Infantry, 16, 600, 30, 77, 5),
        new(21, GameSpriteFaction.Remnants, ProductionProductKind.Infantry, 17, 100, 7, 75, 0),
        new(22, GameSpriteFaction.Ashborn, ProductionProductKind.Infantry, 17, 100, 7, 76, 0),
        new(23, GameSpriteFaction.Mechanoids, ProductionProductKind.Infantry, 17, 100, 7, 77, 0),
        new(24, GameSpriteFaction.Remnants, ProductionProductKind.Infantry, 18, 250, 25, 75, 4),
        new(25, GameSpriteFaction.Ashborn, ProductionProductKind.Infantry, 18, 250, 25, 76, 4),
        new(26, GameSpriteFaction.Mechanoids, ProductionProductKind.Infantry, 18, 500, 25, 77, 4),
        new(42, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 27, 5000, 270, 78, 5),
        new(43, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 27, 5000, 270, 79, 5),
        new(44, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 27, 5000, 270, 80, 5),
        new(45, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 28, 1000, 50, 78, 0),
        new(46, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 28, 1000, 50, 79, 0),
        new(47, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 28, 1000, 50, 80, 0),
        new(48, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 26, 1000, 100, 78, 2),
        new(49, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 26, 1000, 100, 79, 2),
        new(50, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 26, 1000, 100, 80, 2),
        new(51, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 19, 200, 10, 78, 0),
        new(52, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 20, 500, 20, 78, 1),
        new(53, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 21, 300, 15, 78, 0),
        new(54, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 22, 800, 25, 78, 2),
        new(55, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 23, 1000, 30, 78, 3),
        new(56, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 24, 1250, 35, 78, 4),
        new(57, GameSpriteFaction.Remnants, ProductionProductKind.Vehicle, 25, 1500, 40, 78, 5),
        new(58, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 19, 200, 10, 79, 0),
        new(59, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 20, 300, 15, 79, 0),
        new(60, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 21, 500, 20, 79, 1),
        new(61, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 22, 800, 25, 79, 2),
        new(62, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 23, 1000, 30, 79, 3),
        new(63, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 24, 1250, 35, 79, 4),
        new(64, GameSpriteFaction.Ashborn, ProductionProductKind.Vehicle, 25, 1500, 40, 79, 5),
        new(65, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 19, 200, 10, 80, 0),
        new(66, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 20, 300, 15, 80, 0),
        new(67, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 21, 500, 20, 80, 1),
        new(68, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 22, 800, 25, 80, 2),
        new(69, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 23, 1000, 30, 80, 3),
        new(70, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 24, 1250, 35, 80, 4),
        new(71, GameSpriteFaction.Mechanoids, ProductionProductKind.Vehicle, 25, 1500, 40, 80, 5),
        new(72, GameSpriteFaction.Remnants, ProductionProductKind.Building, 29, 1500, 60, 72, 0),
        new(73, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 29, 1500, 60, 73, 0),
        new(74, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 29, 1500, 60, 74, 0),
        new(75, GameSpriteFaction.Remnants, ProductionProductKind.Building, 30, 400, 30, 72, 0),
        new(76, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 30, 400, 30, 73, 0),
        new(77, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 30, 400, 30, 74, 0),
        new(78, GameSpriteFaction.Remnants, ProductionProductKind.Building, 31, 800, 30, 72, 0),
        new(79, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 31, 800, 30, 73, 0),
        new(80, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 31, 800, 30, 74, 0),
        new(81, GameSpriteFaction.Remnants, ProductionProductKind.Building, 32, 500, 45, 72, 0),
        new(82, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 32, 500, 45, 73, 0),
        new(83, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 32, 500, 45, 74, 0),
        new(84, GameSpriteFaction.Remnants, ProductionProductKind.Building, 33, 2000, 80, 72, 0),
        new(85, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 33, 2000, 80, 73, 0),
        new(86, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 33, 2000, 80, 74, 0),
        new(90, GameSpriteFaction.Remnants, ProductionProductKind.Building, 34, 2000, 60, 72, 5),
        new(91, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 34, 2000, 60, 73, 5),
        new(92, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 34, 2000, 60, 74, 5),
        new(93, GameSpriteFaction.Remnants, ProductionProductKind.Building, 35, 1000, 30, 72, 3),
        new(94, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 35, 1000, 30, 73, 3),
        new(95, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 35, 1000, 30, 74, 3),
        new(96, GameSpriteFaction.Remnants, ProductionProductKind.Building, 36, 500, 45, 72, 1),
        new(97, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 36, 500, 45, 73, 1),
        new(98, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 36, 500, 45, 74, 1),
        new(99, GameSpriteFaction.Remnants, ProductionProductKind.Building, 37, 700, 30, 72, 0),
        new(100, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 37, 700, 30, 73, 0),
        new(101, GameSpriteFaction.Mechanoids, ProductionProductKind.Building, 37, 700, 30, 74, 0),
        new(102, GameSpriteFaction.Ashborn, ProductionProductKind.Building, 111, 1500, 60, 73, 5),
        new(103, GameSpriteFaction.Remnants, ProductionProductKind.Tower, 38, 800, 15, 81, 1),
        new(104, GameSpriteFaction.Ashborn, ProductionProductKind.Tower, 38, 800, 15, 82, 1),
        new(105, GameSpriteFaction.Mechanoids, ProductionProductKind.Tower, 38, 800, 15, 83, 1),
        new(106, GameSpriteFaction.Remnants, ProductionProductKind.Tower, 39, 1200, 30, 81, 2),
        new(107, GameSpriteFaction.Ashborn, ProductionProductKind.Tower, 39, 1200, 30, 82, 2),
        new(108, GameSpriteFaction.Mechanoids, ProductionProductKind.Tower, 39, 1200, 30, 83, 2),
        new(109, GameSpriteFaction.Remnants, ProductionProductKind.Tower, 40, 2500, 45, 81, 3),
        new(110, GameSpriteFaction.Ashborn, ProductionProductKind.Tower, 40, 2500, 45, 82, 3),
        new(111, GameSpriteFaction.Mechanoids, ProductionProductKind.Tower, 40, 2500, 45, 83, 3),
        new(112, GameSpriteFaction.Remnants, ProductionProductKind.Tower, 41, 3500, 60, 81, 4),
        new(113, GameSpriteFaction.Ashborn, ProductionProductKind.Tower, 41, 3500, 60, 82, 4),
        new(114, GameSpriteFaction.Mechanoids, ProductionProductKind.Tower, 41, 3500, 60, 83, 4),
        new(115, GameSpriteFaction.Remnants, ProductionProductKind.Barrier, 42, 100, 5, 72, 2),
        new(116, GameSpriteFaction.Ashborn, ProductionProductKind.Barrier, 42, 100, 5, 73, 2),
        new(117, GameSpriteFaction.Mechanoids, ProductionProductKind.Barrier, 42, 100, 5, 74, 2),
        new(118, GameSpriteFaction.Remnants, ProductionProductKind.Barrier, 43, 500, 15, 72, 4),
        new(119, GameSpriteFaction.Ashborn, ProductionProductKind.Barrier, 43, 500, 15, 73, 4),
        new(120, GameSpriteFaction.Mechanoids, ProductionProductKind.Barrier, 43, 500, 15, 74, 4),
        new(124, GameSpriteFaction.Remnants, ProductionProductKind.Aircraft, 107, 2000, 120, 78, 5),
        new(125, GameSpriteFaction.Ashborn, ProductionProductKind.Aircraft, 107, 2000, 120, 79, 5),
        new(126, GameSpriteFaction.Mechanoids, ProductionProductKind.Aircraft, 107, 2000, 120, 80, 5),
        new(127, GameSpriteFaction.Remnants, ProductionProductKind.Aircraft, 108, 2500, 150, 78, 5),
        new(128, GameSpriteFaction.Ashborn, ProductionProductKind.Aircraft, 108, 2500, 150, 79, 5),
        new(129, GameSpriteFaction.Mechanoids, ProductionProductKind.Aircraft, 108, 2500, 150, 80, 5),
        new(130, GameSpriteFaction.Remnants, ProductionProductKind.Aircraft, 109, 2000, 135, 78, 4),
        new(131, GameSpriteFaction.Ashborn, ProductionProductKind.Aircraft, 109, 2000, 135, 79, 4),
        new(132, GameSpriteFaction.Mechanoids, ProductionProductKind.Aircraft, 109, 2000, 135, 80, 4),
        new(133, GameSpriteFaction.Remnants, ProductionProductKind.Prototype, 69, 500, 20, 78, 1),
        new(134, GameSpriteFaction.Ashborn, ProductionProductKind.Prototype, 69, 500, 20, 79, 1),
        new(135, GameSpriteFaction.Mechanoids, ProductionProductKind.Prototype, 69, 500, 20, 80, 1),
        new(136, GameSpriteFaction.Remnants, ProductionProductKind.Prototype, 70, 500, 40, 78, 3),
        new(137, GameSpriteFaction.Ashborn, ProductionProductKind.Prototype, 70, 500, 40, 79, 3),
        new(138, GameSpriteFaction.Mechanoids, ProductionProductKind.Prototype, 70, 500, 40, 80, 3),
        new(139, GameSpriteFaction.Remnants, ProductionProductKind.Prototype, 71, 500, 60, 78, 4),
        new(140, GameSpriteFaction.Ashborn, ProductionProductKind.Prototype, 71, 500, 60, 79, 4),
        new(141, GameSpriteFaction.Mechanoids, ProductionProductKind.Prototype, 71, 500, 60, 80, 4),
    ];
}
