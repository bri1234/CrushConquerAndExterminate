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

/// <summary>Provides weapon descriptors indexed by weapon identifier.</summary>
public static class WeaponCatalog
{
    /// <summary>The explosion of an aircraft destroyed while airborne.</summary>
    public const int AircraftCrashWeaponId = 1;

    /// <summary>The explosion of a TNT module on a small chassis.</summary>
    public const int SmallDemolitionWeaponId = 2;

    /// <summary>The explosion of a TNT module on a medium chassis.</summary>
    public const int LargeDemolitionWeaponId = 3;

    /// <summary>The number of weapon descriptors in the table.</summary>
    private const int WeaponCount = 90;

    private static readonly IReadOnlyList<WeaponDefinition> WeaponList = Load();
    private static readonly IReadOnlyDictionary<int, WeaponDefinition> WeaponsById =
        WeaponList.ToDictionary(weapon => weapon.WeaponId);

    /// <summary>Gets all weapon descriptors ordered by identifier.</summary>
    public static IReadOnlyList<WeaponDefinition> All => WeaponList;

    /// <summary>
    /// Gets one weapon descriptor by its stable identifier.
    /// </summary>
    /// <param name="weaponId">The stable weapon identifier.</param>
    /// <returns>The matching descriptor.</returns>
    public static WeaponDefinition Get(int weaponId) => WeaponsById[weaponId];

    /// <summary>
    /// Tries to get one weapon descriptor by its stable identifier.
    /// </summary>
    /// <param name="weaponId">The stable weapon identifier.</param>
    /// <param name="weapon">Receives the descriptor when one exists.</param>
    /// <returns>Whether a descriptor with that identifier exists.</returns>
    public static bool TryGet(int weaponId, [NotNullWhen(true)] out WeaponDefinition? weapon) =>
        WeaponsById.TryGetValue(weaponId, out weapon);

    /// <summary>
    /// Loads and validates the compiled weapon descriptors.
    /// </summary>
    /// <returns>The descriptors in ascending identifier order.</returns>
    private static IReadOnlyList<WeaponDefinition> Load()
    {
        WeaponDefinition[] weapons = WeaponData.Create();
        int[] ids = weapons.Select(weapon => weapon.WeaponId).ToArray();
        if (!ids.SequenceEqual(ids.Order()) || ids.Distinct().Count() != ids.Length)
        {
            throw new InvalidDataException(
                "The compiled weapon descriptors are not in ascending identifier order.");
        }

        if (!ids.SequenceEqual(Enumerable.Range(0, WeaponCount)))
        {
            throw new InvalidDataException(
                $"The compiled weapon descriptors must cover the identifiers 0 to {WeaponCount - 1}.");
        }

        return Array.AsReadOnly(weapons);
    }
}
