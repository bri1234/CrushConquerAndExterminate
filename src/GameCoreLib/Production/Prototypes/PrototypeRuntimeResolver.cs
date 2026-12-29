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
/// Resolves and validates the instance-specific parts of a modular vehicle.
/// </summary>
public static class PrototypeRuntimeResolver
{
    /// <summary>
    /// Tries to resolve a chassis definition and configuration word.
    /// </summary>
    /// <param name="definitionId">The entity-definition identifier.</param>
    /// <param name="configurationWord">The persisted prototype configuration word.</param>
    /// <param name="configuration">Receives the decoded configuration.</param>
    /// <param name="weapon">Receives the mounted upper-assembly definition.</param>
    /// <returns><see langword="true"/> when all instance data matches.</returns>
    public static bool TryResolve(
        int definitionId,
        int configurationWord,
        out PrototypeConfiguration configuration,
        [NotNullWhen(true)] out PrototypeWeaponDefinition? weapon)
    {
        configuration = default;
        weapon = null;
        if ((uint)configurationWord > ushort.MaxValue ||
            !PrototypeChassisResolver.IsChassisDefinition(definitionId) ||
            !PrototypeConfiguration.TryFromConfigurationWord(
                (ushort)configurationWord,
                out configuration) ||
            PrototypeChassisResolver.GetChassisSize(definitionId) != configuration.ChassisSize ||
            PrototypeChassisResolver.GetFactionColumn(definitionId) !=
                configuration.WeaponIndex % PrototypeModuleCatalog.FactionVariantCount)
        {
            return false;
        }

        weapon = PrototypeWeaponCatalog.Get(configuration.WeaponIndex);
        return true;
    }
}
