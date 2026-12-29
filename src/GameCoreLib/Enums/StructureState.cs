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

namespace GameCoreLib.Enums;

/// <summary>
/// Identifies the current lifecycle state of a structure.
/// </summary>
public enum StructureState
{
    /// <summary>
    /// The structure is playing the deployment transformation of its source vehicle.
    /// </summary>
    Transforming,

    /// <summary>
    /// The structure is under construction.
    /// </summary>
    Constructing,

    /// <summary>
    /// The structure is fully operational.
    /// </summary>
    Operational,

    /// <summary>
    /// The structure is being violently destroyed after receiving lethal damage.
    /// Destruction effects play until the structure is removed.
    /// </summary>
    Destroying,

    /// <summary>
    /// The structure is being deliberately dismantled for recycling.
    /// Its construction phases play in reverse without destruction effects.
    /// </summary>
    Recycling,
}
