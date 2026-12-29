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

namespace GameCoreLib.Combat;

/// <summary>Provides the combat values for each entity definition.</summary>
/// <remarks>
/// The identifiers are the same ones <c>UnitDefinitionCatalog</c> and
/// <c>BuildingDefinitionCatalog</c> already use, so no mapping table is needed.
/// </remarks>
public static class CombatDefinitionCatalog
{
    /// <summary>The number of entity definitions in the data.</summary>
    private const int DefinitionCount = 159;

    private static readonly IReadOnlyList<CombatDefinition> DefinitionList = Load();
    private static readonly IReadOnlyDictionary<int, CombatDefinition> DefinitionsById =
        DefinitionList.ToDictionary(definition => definition.DefinitionId);

    /// <summary>Gets all combat definitions ordered by identifier.</summary>
    public static IReadOnlyList<CombatDefinition> All => DefinitionList;

    /// <summary>
    /// Gets one combat definition by its stable identifier.
    /// </summary>
    /// <param name="definitionId">The stable entity-definition identifier.</param>
    /// <returns>The matching combat definition.</returns>
    public static CombatDefinition Get(int definitionId) => DefinitionsById[definitionId];

    /// <summary>
    /// Tries to get one combat definition by its stable identifier.
    /// </summary>
    /// <param name="definitionId">The stable entity-definition identifier.</param>
    /// <param name="definition">Receives the definition when one exists.</param>
    /// <returns>Whether a definition with that identifier exists.</returns>
    public static bool TryGet(
        int definitionId,
        [NotNullWhen(true)] out CombatDefinition? definition) =>
        DefinitionsById.TryGetValue(definitionId, out definition);

    /// <summary>
    /// Gets the weapon descriptors of one attack-capable definition.
    /// </summary>
    /// <param name="definition">The definition whose channels are requested.</param>
    /// <returns>One descriptor per attack channel, in channel order.</returns>
    public static IEnumerable<WeaponDefinition> GetWeapons(CombatDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.WeaponIds.Select(WeaponCatalog.Get);
    }

    /// <summary>
    /// Loads and validates the compiled combat definitions.
    /// </summary>
    /// <returns>The definitions in ascending identifier order.</returns>
    private static IReadOnlyList<CombatDefinition> Load()
    {
        CombatDefinition[] definitions = CombatDefinitionData.Create();
        int[] ids = definitions.Select(definition => definition.DefinitionId).ToArray();
        if (!ids.SequenceEqual(Enumerable.Range(0, DefinitionCount)))
        {
            throw new InvalidDataException(
                $"The compiled combat definitions must cover the identifiers 0 to {DefinitionCount - 1}.");
        }

        foreach (CombatDefinition definition in definitions)
        {
            foreach (int weaponId in definition.WeaponIds)
            {
                if (!WeaponCatalog.TryGet(weaponId, out _))
                {
                    throw new InvalidDataException(
                        $"Combat definition {definition.DefinitionId} refers to unknown weapon {weaponId}.");
                }
            }
        }

        return Array.AsReadOnly(definitions);
    }
}
