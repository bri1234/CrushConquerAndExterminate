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

using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotArgon.Managers.Units;

/// <summary>One unit a factory can be told to build: a regular product or a prototype design.</summary>
/// <param name="Product">The regular product, or the chassis of a design.</param>
/// <param name="Design">The prototype design mounted on the chassis, or null for a regular product.</param>
internal sealed record UnitCandidate(ProductionDefinition Product, PrototypeConfiguration? Design = null)
{
    /// <summary>Gets the definition of the finished unit.</summary>
    internal int DefinitionId => Product.DefinitionId;

    /// <summary>Gets the definition of the building that makes the unit.</summary>
    internal int ProducerDefinitionId => Product.ProducerDefinitionId;

    /// <summary>Gets the catalog price of one copy, which compares candidates; a budget needs <c>ProductionBudget.Price</c>.</summary>
    internal int Cost => Design?.TotalCost ?? Product.Cost;

    /// <summary>Gets the production time of one copy in seconds.</summary>
    internal int ProductionTimeSeconds => Design?.TotalProductionTimeSeconds ?? Product.ProductionTimeSeconds;

    /// <summary>Gets the configuration word that selects the unit's weapons, or zero for a regular product.</summary>
    internal int ConfigurationWord => Design?.ToConfigurationWord() ?? 0;
}
