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

namespace GameCoreLib.Production.Prototypes;

/// <summary>
/// Provides the validated runtime definitions of all modular-vehicle upper assemblies.
/// </summary>
public static class PrototypeWeaponCatalog
{
    private static readonly IReadOnlyList<PrototypeWeaponDefinition> Definitions = Load();

    /// <summary>Gets all definitions in module-table order.</summary>
    public static IReadOnlyList<PrototypeWeaponDefinition> All => Definitions;

    /// <summary>Gets one definition by module-table index.</summary>
    /// <param name="weaponIndex">The module-table index.</param>
    /// <returns>The matching definition.</returns>
    public static PrototypeWeaponDefinition Get(int weaponIndex)
    {
        if ((uint)weaponIndex >= Definitions.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(weaponIndex));
        }

        return Definitions[weaponIndex];
    }

    /// <summary>Tries to get one definition by module-table index.</summary>
    /// <param name="weaponIndex">The module-table index.</param>
    /// <param name="definition">Receives the matching definition.</param>
    /// <returns><see langword="true"/> when the index is valid.</returns>
    public static bool TryGet(
        int weaponIndex,
        [NotNullWhen(true)] out PrototypeWeaponDefinition? definition)
    {
        definition = (uint)weaponIndex < Definitions.Count
            ? Definitions[weaponIndex]
            : null;
        return definition is not null;
    }

    /// <summary>Loads and validates the compiled definitions.</summary>
    /// <returns>The validated read-only list.</returns>
    private static IReadOnlyList<PrototypeWeaponDefinition> Load()
    {
        PrototypeWeaponDefinition[] definitions = PrototypeWeaponDefinitionData.Create();
        if (definitions.Length != PrototypeModuleCatalog.FirstSupportIndex)
        {
            throw new InvalidDataException(
                $"The compiled prototype weapon catalog must contain " +
                $"{PrototypeModuleCatalog.FirstSupportIndex} definitions.");
        }

        for (int index = 0; index < definitions.Length; index++)
        {
            PrototypeWeaponDefinition definition = definitions[index];
            bool isTransport = definition.Role == PrototypeWeaponRole.Transport;
            bool isWeapon = definition.Role == PrototypeWeaponRole.Weapon;
            if (definition.WeaponIndex != index ||
                !Enum.IsDefined(definition.Role) ||
                isTransport != (definition.TransportCapacity > 0) ||
                isWeapon != definition.WeaponId.HasValue)
            {
                throw new InvalidDataException(
                    $"The compiled prototype weapon definition {index} is invalid.");
            }
        }

        return Array.AsReadOnly(definitions);
    }
}
