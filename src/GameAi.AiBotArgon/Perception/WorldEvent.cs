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

namespace GameAi.AiBotArgon.Perception;

/// <summary>
/// Names the changes the world model derives by comparing two consecutive observations.
/// </summary>
/// <remarks>
/// Reacting to a change is cheaper and faster than rescanning the whole world on a fixed timer,
/// so these are the signals that let the layers above decide when there is anything to decide.
/// </remarks>
public enum WorldEventKind
{
    /// <summary>
    /// An own mobile unit that was alive before is gone or has no hit points left; a vehicle that
    /// deployed into a structure or a technician that entered a building to repair it is not lost.
    /// </summary>
    OwnUnitLost,

    /// <summary>An own structure that was alive before is gone or has no hit points left.</summary>
    OwnStructureLost,

    /// <summary>An own structure finished construction and became operational.</summary>
    OwnStructureCompleted,

    /// <summary>An enemy unit or structure became visible for the first time in this match.</summary>
    EnemyContact,

    /// <summary>An enemy structure was observed that the model had not recorded before.</summary>
    EnemyStructureDiscovered,

    /// <summary>A remembered enemy structure was confirmed destroyed or absent and was forgotten.</summary>
    EnemyStructureGone,

    /// <summary>An enemy unit type was observed that the model had not recorded before.</summary>
    EnemyUnitTypeDiscovered,
}

/// <summary>
/// Reports one observed change, without interpreting what should be done about it.
/// </summary>
/// <param name="Kind">The kind of change that was observed.</param>
/// <param name="Tick">The tick of the observation in which the change was detected.</param>
/// <param name="EntityId">The entity the change refers to.</param>
/// <param name="DefinitionId">The unit or building definition of that entity.</param>
public sealed record WorldEvent(WorldEventKind Kind, int Tick, Guid EntityId, int DefinitionId);
