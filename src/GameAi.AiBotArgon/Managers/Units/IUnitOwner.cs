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

/// <summary>A manager that owns units and commands them exclusively.</summary>
/// <remarks>
/// Every unit belongs to at most one manager. A manager that claims new units first asks
/// <see cref="DecisionContext.IsOwnedByAnother"/>, so two managers that ordered the same kind of unit never
/// both take the same new unit; the manager that runs earlier in a decision claims a contested unit first.
/// </remarks>
internal interface IUnitOwner
{
    /// <summary>Gets the identifiers of the living units this manager owns.</summary>
    IReadOnlySet<Guid> AssignedUnitIds { get; }
}
