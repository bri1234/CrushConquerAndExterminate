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
using GameCoreLib.Enums;

namespace GameCoreLib.Economy;

/// <summary>
/// Resolves which units a repair bay may service and when it is able to do so.
/// </summary>
internal static class RepairBayPolicy
{
    /// <summary>
    /// Gets whether one owned living unit can be sent to a repair bay.
    /// </summary>
    /// <param name="unit">The prospective unit.</param>
    /// <param name="playerId">The player issuing the order.</param>
    /// <returns>Whether the unit is an eligible damaged vehicle.</returns>
    internal static bool CanBeRepaired(MobileEntity unit, int playerId)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return unit is Vehicle &&
            unit.OwnerId == playerId &&
            !unit.IsDestroyed &&
            unit.HitPoints < unit.MaximumHitPoints;
    }

    /// <summary>
    /// Gets whether one owned building can currently service vehicles.
    /// </summary>
    /// <param name="building">The prospective repair bay.</param>
    /// <param name="playerId">The player issuing the order.</param>
    /// <returns>Whether the building is a usable repair bay of that player.</returns>
    internal static bool IsUsable(Building building, int playerId)
    {
        ArgumentNullException.ThrowIfNull(building);
        return building.IsRepairBay &&
            building.OwnerId == playerId &&
            building.State == StructureState.Operational &&
            !building.IsDestroyed;
    }
}
