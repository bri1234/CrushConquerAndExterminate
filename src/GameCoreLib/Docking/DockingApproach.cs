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

using GameCoreLib.Entity;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Docking;

/// <summary>
/// Provides the geometry shared by every unit that drives into a structure.
/// </summary>
internal static class DockingApproach
{
    /// <summary>Half-turn added to the entry waypoint facing.</summary>
    private const int HalfTurnAngle = 0x80;

    /// <summary>
    /// Turns a unit so its rear points at the docking position.
    /// </summary>
    /// <param name="unit">The unit waiting on its approach cell.</param>
    /// <param name="dockPosition">The docking position the unit backs into.</param>
    internal static bool AlignForBacking(MobileEntity unit, FixedVector2 dockPosition)
    {
        ArgumentNullException.ThrowIfNull(unit);
        byte towardsDock = KkndDirectionAngle.FromVector(
            dockPosition.X.RawValue - unit.Position.X.RawValue,
            dockPosition.Y.RawValue - unit.Position.Y.RawValue,
            unit.BodyAngle);
        int direction = KkndDirectionAngle.ToEightDirection(
            checked((byte)((towardsDock + HalfTurnAngle) & 0xFF)));
        byte desired = KkndDirectionAngle.FromEightDirection(direction);
        int step = UnitTurning.GetAnglePerTick(UnitDefinitionCatalog.Get(unit.DefinitionId));
        unit.ApplyRotation(UnitTurning.StepToward(unit.BodyAngle, desired, step));
        return unit.BodyAngle == desired;
    }

    /// <summary>Calculates the Manhattan distance used for queue admission.</summary>
    /// <param name="first">The first cell.</param>
    /// <param name="second">The second cell.</param>
    /// <returns>The non-negative Manhattan distance.</returns>
    internal static int GetManhattanDistance(Point first, Point second) =>
        Math.Abs(first.X - second.X) + Math.Abs(first.Y - second.Y);
}
