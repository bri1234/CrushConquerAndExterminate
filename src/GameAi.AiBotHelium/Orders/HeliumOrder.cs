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

namespace GameAi.AiBotHelium.Orders;

/// <summary>Tells what an order asks the order processor to start.</summary>
internal enum HeliumOrderKind
{
    /// <summary>Construct a building.</summary>
    Building,

    /// <summary>Produce a unit.</summary>
    Unit,

    /// <summary>Upgrade a building through a research building.</summary>
    Upgrade,
}

/// <summary>One entry of the order list the rules fill in every decision.</summary>
/// <param name="Priority">The fixed priority of the rule; higher orders are processed first.</param>
/// <param name="Kind">What the order starts.</param>
/// <param name="DefinitionId">The building or unit to start, or the definition of the building to upgrade.</param>
/// <param name="ReferenceId">
/// The building to upgrade for an upgrade, the extractor a power station belongs to, or null.
/// </param>
/// <param name="PrototypeConfiguration">The chassis and weapon of a modular unit, or null for a regular product.</param>
internal sealed record HeliumOrder(int Priority, HeliumOrderKind Kind, int DefinitionId, Guid? ReferenceId = null,
    PrototypeConfiguration? PrototypeConfiguration = null);
