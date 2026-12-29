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

namespace GameAi.AiBotArgon.Managers.Production;

/// <summary>The priority classes of spending, from the lowest to the highest.</summary>
/// <remarks>
/// A request that waits for its command keeps its price from every lower class (<see cref="ProductionBudget"/>), and
/// the production manager carries out the requests of a higher class first. Technology ranks above the army: a
/// factory level that unlocks clearly better units is paid before more units of the old kind, and an upgrade is
/// bought once while the army spends again and again.
/// </remarks>
internal enum BudgetClass
{
    /// <summary>Towers beyond the camp standard, from money nothing else needs.</summary>
    Surplus,

    /// <summary>Units for the army, defenders without a threat, and a second factory.</summary>
    Army,

    /// <summary>Upgrades of factories, power stations and the weapons building.</summary>
    Technology,

    /// <summary>The opening's sequence, new routes, tankers and the scout.</summary>
    Economy,

    /// <summary>Lost buildings of the camp standard.</summary>
    Rebuild,

    /// <summary>Defenders against a threat beyond an area's minimum, and route parts whose loss stopped the income.</summary>
    Emergency,
}
