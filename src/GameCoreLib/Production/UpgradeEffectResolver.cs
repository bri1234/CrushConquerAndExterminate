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

namespace GameCoreLib.Production;

/// <summary>Resolves the effects of building upgrades.</summary>
public static class UpgradeEffectResolver
{
    /// <summary>The highest regular building upgrade level.</summary>
    public const int MaximumUpgradeLevel = 5;

    private static readonly int[] ArmorBonuses = [0, 15, 30, 46, 61, 76];
    private static readonly int[] UpgradeCosts = [350, 330, 310, 290, 270, 250];
    private static readonly int[] UpgradeTimes = [25, 24, 23, 22, 21, 20];
    private static readonly int[] OilConversionFactors =
        [65536, 68813, 72090, 75367, 78644, 81921];

    /// <summary>
    /// Determines whether a regular building exposes upgrade levels.
    /// </summary>
    /// <param name="buildingDefinitionId">The building definition identifier.</param>
    /// <returns><see langword="true"/> for a supported upgrade target.</returns>
    public static bool IsUpgradeableBuilding(int buildingDefinitionId) =>
        buildingDefinitionId is >= 72 and <= 86 or >= 96 and <= 101;

    /// <summary>
    /// Determines whether a building owns the player's shared weapons research level.
    /// </summary>
    public static bool IsFactionWideWeaponsBuilding(int buildingDefinitionId) =>
        buildingDefinitionId is >= 81 and <= 83;

    /// <summary>
    /// Determines whether a building can initiate another building's upgrade.
    /// </summary>
    public static bool IsResearchBuilding(int buildingDefinitionId) =>
        buildingDefinitionId is >= 99 and <= 101;

    /// <summary>
    /// Gets the additional armor copied to a newly produced vehicle or aircraft.
    /// </summary>
    public static int GetArmorBonus(int weaponsUpgradeLevel) =>
        ArmorBonuses[ValidateLevel(weaponsUpgradeLevel)];

    /// <summary>
    /// Gets the 16.16 oil conversion factor of a power building.
    /// </summary>
    public static int GetOilConversionFactor(int powerBuildingUpgradeLevel) =>
        OilConversionFactors[ValidateLevel(powerBuildingUpgradeLevel)];

    /// <summary>
    /// Gets the relative integer repair-rate factor of a repair building.
    /// </summary>
    public static int GetRepairRateFactor(int repairBuildingUpgradeLevel) =>
        ValidateLevel(repairBuildingUpgradeLevel) + 2;

    /// <summary>
    /// Gets the price of an upgrade initiated by a research building at the supplied level.
    /// </summary>
    public static int GetUpgradeCost(int researchBuildingUpgradeLevel) =>
        UpgradeCosts[ValidateLevel(researchBuildingUpgradeLevel)];

    /// <summary>
    /// Gets the nominal duration of an upgrade initiated by a research building at the supplied level.
    /// </summary>
    public static int GetUpgradeTimeSeconds(int researchBuildingUpgradeLevel) =>
        UpgradeTimes[ValidateLevel(researchBuildingUpgradeLevel)];

    /// <summary>
    /// Validates and returns one regular upgrade level.
    /// </summary>
    private static int ValidateLevel(int level)
    {
        if ((uint)level > MaximumUpgradeLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }

        return level;
    }
}
