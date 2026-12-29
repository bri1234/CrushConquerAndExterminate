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

using GameCoreLib.Buildings;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameCoreLib.Entity;

/// <summary>
/// Represents a stationary building in the game world.
/// </summary>
public sealed class Building : StructureEntity
{
    /// <summary>
    /// Gets whether this building extracts oil from an occupied oil source.
    /// </summary>
    public bool IsOilExtractor =>
        BuildingDefinitionCatalog.TryGet(DefinitionId, out BuildingDefinition? definition) &&
        definition.RequiresOilPatch;

    /// <summary>
    /// Gets whether this building is a faction-specific repair bay for vehicles.
    /// </summary>
    public bool IsRepairBay =>
        BuildingDefinitionCatalog.TryGet(DefinitionId, out BuildingDefinition? definition) &&
        definition.IsRepairBay;

    /// <summary>
    /// Gets whether this repair bay currently restores the hit points of a docked vehicle.
    /// </summary>
    public bool IsRepairingVehicle
    {
        get; private set;
    }

    /// <summary>
    /// Gets the remaining oil held by an oil-extractor building.
    /// </summary>
    public int OilContent
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether extraction leaves this building's oil content unchanged.
    /// </summary>
    public bool IsOilUnlimited
    {
        get; private set;
    }

    /// <summary>
    /// Gets this building's upgrade level, including the owner's weapons research level.
    /// </summary>
    public int UpgradeLevel
    {
        get; private set;
    }

    /// <summary>
    /// Gets where finished units gather, or <see langword="null"/> when none is set.
    /// </summary>
    /// <remarks>
    /// The player sets it by holding shift and clicking the map with the building selected,
    /// and clears it with the space key or by shift-clicking the building itself. A unit walks
    /// out of the door first and only then heads for the gathering point, so a blocked doorway
    /// never sends it straight through the building.
    /// </remarks>
    public FixedVector2? RallyPoint
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether this building can produce mobile units.
    /// </summary>
    public bool ProducesMobileUnits =>
        BuildingDefinitionCatalog.TryGet(DefinitionId, out BuildingDefinition? definition) &&
        definition.ProducesMobileUnits;

    /// <summary>
    /// Sets or clears where finished units gather.
    /// </summary>
    /// <param name="rallyPoint">The gathering point, or <see langword="null"/> to clear it.</param>
    internal void SetRallyPoint(FixedVector2? rallyPoint) => RallyPoint = rallyPoint;

    /// <summary>
    /// Creates a building with full hit points.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="definitionId">The non-negative source building-definition identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    public Building(FixedVector2 position, int maximumHitPoints, int ownerId, int definitionId, int spriteId)
        : base(position, maximumHitPoints, ownerId, definitionId, spriteId)
    {
        if (BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) &&
            definition.Family != BuildingFamily.Normal)
        {
            throw new ArgumentException(
                $"Building definition {definitionId} belongs to the {definition.Family} family.",
                nameof(definitionId));
        }

        OilContent = IsOilExtractor ? OilPatch.MaximumOilContent : 0;
    }

    /// <summary>
    /// Sets whether a docked vehicle is currently being repaired inside this repair bay.
    /// </summary>
    /// <param name="repairingVehicle">Whether a docked vehicle is being repaired.</param>
    internal void SetRepairingVehicle(bool repairingVehicle) => IsRepairingVehicle = repairingVehicle;

    /// <summary>
    /// Transfers or restores the deterministic oil state of this extractor.
    /// </summary>
    /// <param name="oilContent">The remaining oil from zero through the source capacity.</param>
    /// <param name="isOilUnlimited">Whether extraction leaves the amount unchanged.</param>
    internal void RestoreOilState(int oilContent, bool isOilUnlimited)
    {
        if (!IsOilExtractor ||
            (uint)oilContent > OilPatch.MaximumOilContent ||
            isOilUnlimited && oilContent != OilPatch.MaximumOilContent)
        {
            throw new ArgumentOutOfRangeException(nameof(oilContent));
        }

        OilContent = oilContent;
        IsOilUnlimited = isOilUnlimited;
    }

    /// <summary>
    /// Removes up to the requested oil amount and returns the amount actually extracted.
    /// </summary>
    /// <param name="requestedAmount">The positive requested amount.</param>
    /// <returns>The extracted amount, limited by the remaining content.</returns>
    internal int ExtractOil(int requestedAmount)
    {
        if (!IsOilExtractor)
        {
            throw new InvalidOperationException("Only an oil-extractor building contains oil.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedAmount);
        int extractedAmount = Math.Min(requestedAmount, OilContent);
        if (!IsOilUnlimited)
        {
            OilContent -= extractedAmount;
        }

        return extractedAmount;
    }

    /// <summary>
    /// Completes one per-building upgrade.
    /// </summary>
    internal void IncreaseUpgradeLevel(int maximumTechnologyLevel)
    {
        if (!UpgradeEffectResolver.IsUpgradeableBuilding(DefinitionId))
        {
            throw new InvalidOperationException($"Building definition {DefinitionId} cannot be upgraded.");
        }

        if (UpgradeLevel >= maximumTechnologyLevel)
        {
            throw new InvalidOperationException("The building is already at its match technology limit.");
        }

        UpgradeLevel++;
    }

    /// <summary>
    /// Restores the persisted per-building upgrade level.
    /// </summary>
    internal void RestoreUpgradeLevel(int upgradeLevel)
    {
        if ((uint)upgradeLevel > UpgradeEffectResolver.MaximumUpgradeLevel ||
            (!UpgradeEffectResolver.IsUpgradeableBuilding(DefinitionId) && upgradeLevel != 0))
        {
            throw new ArgumentOutOfRangeException(nameof(upgradeLevel));
        }

        UpgradeLevel = upgradeLevel;
    }
}
