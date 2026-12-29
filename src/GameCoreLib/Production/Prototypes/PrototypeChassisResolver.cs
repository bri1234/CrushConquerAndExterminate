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

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Production.Prototypes;

/// <summary>
/// Maps prototype chassis between the module table and the entity definitions.
/// </summary>
public static class PrototypeChassisResolver
{
    private static readonly int[] ChassisDefinitionIds =
    [
        133, 136, 139,
        134, 137, 140,
        135, 138, 141,
    ];

    /// <summary>Gets the entity-definition identifiers of all nine chassis.</summary>
    public static IReadOnlyList<int> AllDefinitionIds
    {
        get;
    } =
        Array.AsReadOnly(ChassisDefinitionIds);

    /// <summary>
    /// Gets the entity definition produced by one chassis.
    /// </summary>
    /// <param name="faction">The faction of the producing player.</param>
    /// <param name="chassisSize">The chassis size.</param>
    /// <returns>The entity-definition identifier of the finished vehicle.</returns>
    public static int GetDefinitionId(GameSpriteFaction faction, PrototypeChassisSize chassisSize)
    {
        if (!Enum.IsDefined(chassisSize))
        {
            throw new ArgumentOutOfRangeException(nameof(chassisSize));
        }

        return ChassisDefinitionIds[
            PrototypeModuleCatalog.GetFactionColumn(faction) *
            PrototypeModuleCatalog.ChassisSizeCount + (int)chassisSize];
    }

    /// <summary>
    /// Gets the entity definition produced by one design.
    /// </summary>
    /// <param name="configuration">The design to build.</param>
    /// <param name="faction">The faction of the producing player.</param>
    /// <returns>The entity-definition identifier of the finished vehicle.</returns>
    public static int GetDefinitionId(
        PrototypeConfiguration configuration,
        GameSpriteFaction faction) =>
        GetDefinitionId(faction, configuration.ChassisSize);

    /// <summary>
    /// Determines whether one entity definition is a modular prototype chassis.
    /// </summary>
    /// <param name="definitionId">The entity-definition identifier to test.</param>
    /// <returns><see langword="true"/> for the definitions 133 through 141.</returns>
    public static bool IsChassisDefinition(int definitionId) =>
        ChassisDefinitionIds.Contains(definitionId);

    /// <summary>Gets the chassis size represented by one prototype entity definition.</summary>
    /// <param name="definitionId">The prototype entity-definition identifier.</param>
    /// <returns>The represented chassis size.</returns>
    public static PrototypeChassisSize GetChassisSize(int definitionId)
    {
        int index = Array.IndexOf(ChassisDefinitionIds, definitionId);
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(definitionId));
        }

        return (PrototypeChassisSize)(index % PrototypeModuleCatalog.ChassisSizeCount);
    }

    /// <summary>Gets the faction column represented by one prototype entity definition.</summary>
    /// <param name="definitionId">The prototype entity-definition identifier.</param>
    /// <returns>Zero for Remnants, one for Ashborn, and two for Mechanoids.</returns>
    public static int GetFactionColumn(int definitionId)
    {
        int index = Array.IndexOf(ChassisDefinitionIds, definitionId);
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(definitionId));
        }

        return index / PrototypeModuleCatalog.ChassisSizeCount;
    }
}
