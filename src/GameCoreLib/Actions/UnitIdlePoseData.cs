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


namespace GameCoreLib.Actions;

/// <summary>
/// Contains the compiled idle behaviour of every infantry definition.
/// </summary>
internal static class UnitIdlePoseData
{
    /// <summary>Creates all idle-behaviour rows.</summary>
    /// <returns>The rows ordered by unit definition identifier.</returns>
    internal static (
        int DefinitionId,
        int PoseSelector,
        int PoseFrameCount,
        uint PoseTimingValue,
        bool PoseLoops,
        bool HasAttackPose,
        bool SpreadsPose)[] Create() =>
    [
        (6, 0x01E0, 39, 0x111111, true, false, false),
        (7, 0x0200, 9, 0x100000, true, false, false),
        (8, 0x01E0, 8, 0x100000, true, false, false),
        (9, 0x0220, 29, 0x199999, false, true, false),
        (10, 0x0240, 3, 0x100000, true, false, false),
        (11, 0x0200, 15, 0x100000, true, false, false),
        (12, 0x0260, 41, 0x100000, false, false, false),
        (13, 0x01C0, 11, 0x100000, true, false, false),
        (14, 0x0240, 1, 0x100000, true, false, false),
        (15, 0x0200, 29, 0x1067C3, false, false, true),
        (16, 0x0200, 19, 0x100000, true, false, false),
        (17, 0x0240, 1, 0x100000, false, false, false),
        (18, 0x02A0, 33, 0x1DD867, false, false, false),
        (19, 0x01E0, 24, 0x111111, true, false, false),
        (20, -1, 0, 0x000000, false, true, false),
        (21, 0x0160, 23, 0x1DD867, false, false, false),
        (22, 0x0160, 15, 0x100000, true, false, false),
        (23, 0x01C0, 1, 0x100000, false, false, false),
        (24, -1, 0, 0x000000, false, false, false),
        (25, 0x01E0, 11, 0x144F30, true, false, false),
        (26, -1, 0, 0x000000, false, false, false),
        (27, 0x01A0, 13, 0x1AAAAA, true, false, false),
        (28, 0x0160, 23, 0x1DD867, false, false, false),
        (29, 0x0160, 15, 0x100000, true, false, false),
    ];
}
