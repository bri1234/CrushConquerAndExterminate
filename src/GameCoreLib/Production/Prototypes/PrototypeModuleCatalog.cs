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
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Production.Prototypes;

/// <summary>Provides the validated module catalog for modular vehicles.</summary>
public static class PrototypeModuleCatalog
{
    /// <summary>The number of faction variants stored per weapon group.</summary>
    public const int FactionVariantCount = 3;

    /// <summary>The number of weapon groups in the module table.</summary>
    public const int WeaponGroupCount = 11;

    /// <summary>The table index of the first support module.</summary>
    public const int FirstSupportIndex = WeaponGroupCount * FactionVariantCount;

    /// <summary>The number of support modules in the module table.</summary>
    public const int SupportCount = 5;

    /// <summary>The table index of the smallest chassis.</summary>
    public const int FirstChassisIndex = FirstSupportIndex + SupportCount;

    /// <summary>The number of chassis size classes.</summary>
    public const int ChassisSizeCount = 3;

    /// <summary>The total number of module-table records.</summary>
    public const int ModuleCount = FirstChassisIndex + ChassisSizeCount;

    private static readonly IReadOnlyList<PrototypeModule> ModuleList = Load();

    /// <summary>Gets all module-table records ordered by their table index.</summary>
    public static IReadOnlyList<PrototypeModule> All => ModuleList;

    /// <summary>
    /// Gets one module-table record by its table index.
    /// </summary>
    /// <param name="moduleIndex">The zero-based table index.</param>
    /// <returns>The matching module record.</returns>
    public static PrototypeModule Get(int moduleIndex)
    {
        if ((uint)moduleIndex >= ModuleList.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(moduleIndex));
        }

        return ModuleList[moduleIndex];
    }

    /// <summary>
    /// Tries to get one module-table record by its table index.
    /// </summary>
    /// <param name="moduleIndex">The zero-based table index.</param>
    /// <param name="module">Receives the matching module record.</param>
    /// <returns><see langword="true"/> when the index addresses a record.</returns>
    public static bool TryGet(int moduleIndex, [NotNullWhen(true)] out PrototypeModule? module)
    {
        module = (uint)moduleIndex < ModuleList.Count ? ModuleList[moduleIndex] : null;
        return module is not null;
    }

    /// <summary>
    /// Gets the weapon group of one weapon record.
    /// </summary>
    /// <param name="weaponIndex">The table index of a weapon record.</param>
    /// <returns>The zero-based weapon group shared by the three faction variants.</returns>
    public static int GetWeaponGroup(int weaponIndex)
    {
        if ((uint)weaponIndex >= FirstSupportIndex)
        {
            throw new ArgumentOutOfRangeException(nameof(weaponIndex));
        }

        return weaponIndex / FactionVariantCount;
    }

    /// <summary>
    /// Gets the faction variant of one weapon group.
    /// </summary>
    /// <param name="weaponGroup">The zero-based weapon group.</param>
    /// <param name="faction">The faction of the producing player.</param>
    /// <returns>The table index of the weapon record used by that faction.</returns>
    public static int GetWeaponIndex(int weaponGroup, GameSpriteFaction faction)
    {
        if ((uint)weaponGroup >= WeaponGroupCount)
        {
            throw new ArgumentOutOfRangeException(nameof(weaponGroup));
        }

        return weaponGroup * FactionVariantCount + GetFactionColumn(faction);
    }

    /// <summary>Gets the column of one faction in the three-column unlock lists.</summary>
    /// <param name="faction">The faction of the producing player.</param>
    /// <returns>Zero for Remnants, one for Ashborn, and two for Mechanoids.</returns>
    public static int GetFactionColumn(GameSpriteFaction faction) => faction switch
    {
        GameSpriteFaction.Remnants => 0,
        GameSpriteFaction.Ashborn => 1,
        GameSpriteFaction.Mechanoids => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(faction)),
    };

    /// <summary>
    /// Gets the chassis record of one size class.
    /// </summary>
    /// <param name="chassisSize">The chassis size.</param>
    /// <returns>The table index of the chassis record.</returns>
    public static int GetChassisIndex(PrototypeChassisSize chassisSize)
    {
        if (!Enum.IsDefined(chassisSize))
        {
            throw new ArgumentOutOfRangeException(nameof(chassisSize));
        }

        return FirstChassisIndex + (int)chassisSize;
    }

    /// <summary>
    /// Gets the size of one chassis record.
    /// </summary>
    /// <param name="chassisIndex">The table index of a chassis record.</param>
    /// <returns>The chassis size.</returns>
    public static PrototypeChassisSize GetChassisSize(int chassisIndex)
    {
        if ((uint)(chassisIndex - FirstChassisIndex) >= ChassisSizeCount)
        {
            throw new ArgumentOutOfRangeException(nameof(chassisIndex));
        }

        return (PrototypeChassisSize)(chassisIndex - FirstChassisIndex);
    }

    /// <summary>
    /// Loads and validates the compiled module table.
    /// </summary>
    /// <returns>The validated module records.</returns>
    private static IReadOnlyList<PrototypeModule> Load()
    {
        PrototypeModule[] modules = PrototypeModuleData.Create();
        if (modules.Length != ModuleCount)
        {
            throw new InvalidDataException(
                $"The compiled module table must contain {ModuleCount} records.");
        }

        for (int index = 0; index < modules.Length; index++)
        {
            PrototypeModule module = modules[index];
            PrototypeModuleKind expectedKind = index < FirstSupportIndex
                ? PrototypeModuleKind.Weapon
                : index < FirstChassisIndex
                    ? PrototypeModuleKind.Support
                    : PrototypeModuleKind.Chassis;
            int expectedSortKey = expectedKind == PrototypeModuleKind.Support ? 5 : 1;
            if (module.Index != index ||
                module.Kind != expectedKind ||
                module.SortKey != expectedSortKey)
            {
                throw new InvalidDataException(
                    $"The compiled module record {index} does not match the original table layout.");
            }
        }

        if (modules.Skip(FirstSupportIndex).Take(SupportCount)
            .Select(module => module.SupportModule).Distinct().Count() != SupportCount)
        {
            throw new InvalidDataException(
                "Every support module must carry a distinct configuration-word bit.");
        }

        return Array.AsReadOnly(modules);
    }
}
