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

using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotArgon.Managers.Production;

/// <summary>The game command needed to advance one manager's production goal.</summary>
internal enum ProductionRequestKind
{
    Build,
    Produce,
    Upgrade,
}

/// <summary>One requested production action, identified independently of game production orders.</summary>
/// <param name="Id">The request identifier used to suppress duplicate submissions.</param>
/// <param name="Kind">The action to perform.</param>
/// <param name="DefinitionId">The product or building definition.</param>
/// <param name="Quantity">The number of units to produce.</param>
/// <param name="Class">The spending class, which decides the order of execution and what the request reserves.</param>
/// <param name="TargetEntityId">
/// For a building, the extractor, oil source or outpost headquarters near which it should be built; for an upgrade,
/// the building to upgrade; null for ordinary placement or any building of the definition.
/// </param>
/// <param name="Design">The prototype design to mount on the chassis definition, or null for a regular product.</param>
internal sealed record ProductionRequest(Guid Id, ProductionRequestKind Kind, int DefinitionId, int Quantity = 1,
    BudgetClass Class = BudgetClass.Economy, Guid? TargetEntityId = null, PrototypeConfiguration? Design = null);
