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

using System.Diagnostics.CodeAnalysis;

namespace GameCoreLib.Production;

/// <summary>Provides validated production rules for units and structures.</summary>
public static class ProductionDefinitionCatalog
{
    private static readonly IReadOnlyList<ProductionDefinition> DefinitionList = Load();
    private static readonly IReadOnlyDictionary<int, ProductionDefinition> DefinitionsById =
        DefinitionList.ToDictionary(definition => definition.DefinitionId);
    private static readonly IReadOnlySet<int> UnitProducerDefinitionIds = DefinitionList
        .Where(definition => !definition.RequiresPlacement)
        .Select(definition => definition.ProducerDefinitionId)
        .ToHashSet();

    /// <summary>Gets all regular producible products ordered by definition identifier.</summary>
    public static IReadOnlyList<ProductionDefinition> All => DefinitionList;

    /// <summary>
    /// Gets one production definition by its stable entity-definition identifier.
    /// </summary>
    /// <param name="definitionId">The product definition identifier.</param>
    /// <returns>The matching production definition.</returns>
    public static ProductionDefinition Get(int definitionId) => DefinitionsById[definitionId];

    /// <summary>
    /// Tries to get one production definition by its stable identifier.
    /// </summary>
    /// <param name="definitionId">The product definition identifier.</param>
    /// <param name="definition">Receives the matching definition.</param>
    /// <returns><see langword="true"/> when the product is regular and producible.</returns>
    public static bool TryGet(
        int definitionId,
        [NotNullWhen(true)] out ProductionDefinition? definition) =>
        DefinitionsById.TryGetValue(definitionId, out definition);

    /// <summary>
    /// Determines whether a building produces mobile units instead of placed structures.
    /// </summary>
    /// <param name="buildingDefinitionId">The building definition identifier.</param>
    /// <returns><see langword="true"/> for a barracks-, vehicle-, or beast-class producer.</returns>
    public static bool IsUnitProducerBuilding(int buildingDefinitionId) =>
        UnitProducerDefinitionIds.Contains(buildingDefinitionId);

    /// <summary>
    /// Loads and validates all regular products from the compiled runtime data.
    /// </summary>
    private static IReadOnlyList<ProductionDefinition> Load()
    {
        ProductionDefinition[] definitions = ProductionDefinitionData.Create();
        int[] definitionIds = definitions.Select(definition => definition.DefinitionId).ToArray();
        if (definitions.Length == 0 ||
            !definitionIds.SequenceEqual(definitionIds.Order()) ||
            definitionIds.Distinct().Count() != definitions.Length)
        {
            throw new InvalidDataException(
                "The compiled production definitions must be non-empty, unique, and ordered.");
        }

        return Array.AsReadOnly(definitions);
    }
}
