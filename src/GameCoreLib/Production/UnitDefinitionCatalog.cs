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

/// <summary>
/// Provides the entity data needed to instantiate every regularly producible unit.
/// </summary>
public static class UnitDefinitionCatalog
{
    private static readonly IReadOnlyList<UnitDefinition> DefinitionList = Load();

    /// <summary>Gets the bunker units, which never appear in a factory product menu.</summary>
    public static IReadOnlyList<UnitDefinition> BunkerUnits { get; } = Array.AsReadOnly(BunkerUnitDefinitions.Create());

    private static readonly IReadOnlyDictionary<int, UnitDefinition> DefinitionsById =
        DefinitionList.Concat(BunkerUnits).ToDictionary(definition => definition.DefinitionId);

    /// <summary>Gets all producible unit definitions ordered by identifier.</summary>
    public static IReadOnlyList<UnitDefinition> All => DefinitionList;

    /// <summary>
    /// Gets one unit definition by its stable identifier.
    /// </summary>
    public static UnitDefinition Get(int definitionId) => DefinitionsById[definitionId];

    /// <summary>
    /// Tries to get one unit definition by its stable identifier.
    /// </summary>
    public static bool TryGet(
        int definitionId,
        [NotNullWhen(true)] out UnitDefinition? definition) =>
        DefinitionsById.TryGetValue(definitionId, out definition);

    /// <summary>
    /// Loads and validates the compiled unit definitions.
    /// </summary>
    private static IReadOnlyList<UnitDefinition> Load()
    {
        int[] productIds = ProductionDefinitionCatalog.All
            .Where(product => !product.RequiresPlacement)
            .Select(product => product.DefinitionId)
            .ToArray();
        UnitDefinition[] definitions = UnitDefinitionData.Create();
        if (!definitions.Select(definition => definition.DefinitionId).SequenceEqual(productIds))
        {
            throw new InvalidDataException(
                "The compiled unit definitions do not cover every producible unit in order.");
        }

        return Array.AsReadOnly(definitions);
    }
}
