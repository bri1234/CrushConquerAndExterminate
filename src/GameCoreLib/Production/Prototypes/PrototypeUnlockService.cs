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
/// Resolves which prototype modules a player can currently mount.
/// </summary>
/// <remarks>
/// The configurator only becomes usable once both sides contribute: the vehicle factory must
/// offer at least one chassis, and the weapons research must offer at least one weapon.
/// </remarks>
public static class PrototypeUnlockService
{
    /// <summary>
    /// The upgrade level the vehicle factory and the weapons building both need for the configurator.
    /// </summary>
    public const int FirstConfiguratorLevel = 1;

    private static readonly IReadOnlyList<IReadOnlyList<int>> FactoryModules = BuildFactoryModules();
    private static readonly IReadOnlyList<IReadOnlyList<int>>[] WeaponModules = BuildWeaponModules();

    /// <summary>
    /// Gets the chassis and support modules offered by one vehicle factory.
    /// </summary>
    /// <param name="factoryUpgradeLevel">The upgrade level of the vehicle factory.</param>
    /// <returns>Module indices in display order.</returns>
    public static IReadOnlyList<int> GetChassisAndSupportModules(int factoryUpgradeLevel)
    {
        ThrowIfInvalidLevel(factoryUpgradeLevel, nameof(factoryUpgradeLevel));
        return FactoryModules[factoryUpgradeLevel];
    }

    /// <summary>
    /// Gets the weapon modules offered by the player's weapons research.
    /// </summary>
    /// <param name="weaponsUpgradeLevel">The faction-wide weapons research level.</param>
    /// <param name="faction">The faction of the producing player.</param>
    /// <returns>Module indices in display order.</returns>
    public static IReadOnlyList<int> GetWeaponModules(
        int weaponsUpgradeLevel,
        GameSpriteFaction faction)
    {
        ThrowIfInvalidLevel(weaponsUpgradeLevel, nameof(weaponsUpgradeLevel));
        return WeaponModules[PrototypeModuleCatalog.GetFactionColumn(faction)][weaponsUpgradeLevel];
    }

    /// <summary>
    /// Determines whether one module can currently be mounted.
    /// </summary>
    /// <param name="moduleIndex">The module-table index to test.</param>
    /// <param name="factoryUpgradeLevel">The upgrade level of the vehicle factory.</param>
    /// <param name="weaponsUpgradeLevel">The faction-wide weapons research level.</param>
    /// <param name="faction">The faction of the producing player.</param>
    /// <returns><see langword="true"/> when the module is unlocked for that player.</returns>
    public static bool IsUnlocked(
        int moduleIndex,
        int factoryUpgradeLevel,
        int weaponsUpgradeLevel,
        GameSpriteFaction faction) =>
        GetWeaponModules(weaponsUpgradeLevel, faction).Contains(moduleIndex) ||
        GetChassisAndSupportModules(factoryUpgradeLevel).Contains(moduleIndex);

    /// <summary>
    /// Determines whether one vehicle factory can assemble a new prototype design.
    /// </summary>
    /// <param name="factoryUpgradeLevel">The upgrade level of the vehicle factory.</param>
    /// <param name="weaponsUpgradeLevel">The faction-wide weapons research level.</param>
    /// <param name="faction">The faction of the producing player.</param>
    /// <returns><see langword="true"/> when chassis and weapons are both available.</returns>
    public static bool IsConfiguratorAvailable(
        int factoryUpgradeLevel,
        int weaponsUpgradeLevel,
        GameSpriteFaction faction) =>
        GetWeaponModules(weaponsUpgradeLevel, faction).Count > 0 &&
        GetChassisAndSupportModules(factoryUpgradeLevel).Any(moduleIndex =>
            PrototypeModuleCatalog.Get(moduleIndex).Kind == PrototypeModuleKind.Chassis);

    /// <summary>
    /// Throws when an upgrade level lies outside the supported range.
    /// </summary>
    /// <param name="level">The tested upgrade level.</param>
    /// <param name="parameterName">The name of the validated parameter.</param>
    private static void ThrowIfInvalidLevel(int level, string parameterName)
    {
        if ((uint)level > UpgradeEffectResolver.MaximumUpgradeLevel)
        {
            throw new ArgumentOutOfRangeException(parameterName);
        }
    }

    /// <summary>
    /// Throws when a compiled unlock table does not cover every upgrade level.
    /// </summary>
    /// <param name="levelCount">The number of levels in the compiled table.</param>
    private static void ThrowIfIncompleteLevels(int levelCount)
    {
        if (levelCount != UpgradeEffectResolver.MaximumUpgradeLevel + 1)
        {
            throw new InvalidDataException(
                "The compiled unlock lists must cover every supported upgrade level.");
        }
    }

    /// <summary>
    /// Accumulates the chassis and support modules of every upgrade level.
    /// </summary>
    /// <returns>One module list per upgrade level.</returns>
    private static IReadOnlyList<IReadOnlyList<int>> BuildFactoryModules()
    {
        int[][] unlocks = PrototypeUnlockData.CreateFactoryUnlocks();
        ThrowIfIncompleteLevels(unlocks.Length);
        var levels = new IReadOnlyList<int>[unlocks.Length];
        var accumulated = new List<int>();
        for (int level = 0; level < unlocks.Length; level++)
        {
            accumulated.AddRange(unlocks[level]);
            levels[level] = accumulated.ToArray();
        }

        return Array.AsReadOnly(levels);
    }

    /// <summary>
    /// Accumulates the weapon modules of every upgrade level and faction column.
    /// </summary>
    /// <returns>One module list per faction column and upgrade level.</returns>
    private static IReadOnlyList<IReadOnlyList<int>>[] BuildWeaponModules()
    {
        int[][][] unlocks = PrototypeUnlockData.CreateWeaponUnlocks();
        ThrowIfIncompleteLevels(unlocks.Length);
        var columns = new IReadOnlyList<IReadOnlyList<int>>[PrototypeModuleCatalog.FactionVariantCount];
        for (int column = 0; column < columns.Length; column++)
        {
            var levels = new IReadOnlyList<int>[unlocks.Length];
            var accumulated = new List<int>();
            for (int level = 0; level < unlocks.Length; level++)
            {
                accumulated.AddRange(unlocks[level]
                    .Select(triple => triple[column])
                    .Where(moduleIndex => moduleIndex != PrototypeUnlockData.NotAvailable));
                levels[level] = accumulated.ToArray();
            }

            columns[column] = Array.AsReadOnly(levels);
        }

        return columns;
    }
}
