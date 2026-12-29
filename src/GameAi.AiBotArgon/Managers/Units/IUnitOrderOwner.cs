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

namespace GameAi.AiBotArgon.Managers.Units;

/// <summary>Accepts production orders for new units that a manager will own.</summary>
internal interface IUnitOrderOwner
{
    /// <summary>Registers an order for new units owned by this manager.</summary>
    /// <param name="definitionId">The requested unit definition.</param>
    /// <param name="count">The number of new units.</param>
    /// <returns>The order tracked by the manager.</returns>
    UnitOrder OrderUnits(int definitionId, int count);

    /// <summary>Forgets an order whose units will not come, so that it claims no later unit.</summary>
    /// <param name="order">An order registered with <see cref="OrderUnits"/>.</param>
    void CancelOrder(UnitOrder order);
}
