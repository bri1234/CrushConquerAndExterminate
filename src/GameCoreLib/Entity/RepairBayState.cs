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

namespace GameCoreLib.Entity;

/// <summary>
/// Identifies the current phase of a vehicle sent to a repair bay.
/// </summary>
public enum RepairBayState
{
    /// <summary>The vehicle has no repair order.</summary>
    None,

    /// <summary>The vehicle travels to the approach cell of its repair bay.</summary>
    TravellingToRepairBay,

    /// <summary>The vehicle waits on a waiting slot until the entrance becomes free.</summary>
    WaitingForRepairBay,

    /// <summary>The vehicle is moving backwards into the repair bay.</summary>
    BackingIntoRepairBay,

    /// <summary>The vehicle is stopped inside the repair bay and regains hit points.</summary>
    Repairing,

    /// <summary>The repaired vehicle is driving forward out of the repair bay.</summary>
    LeavingRepairBay,

    /// <summary>The vehicle drives back to the cell it was standing on when ordered.</summary>
    ReturningToOrigin,
}
