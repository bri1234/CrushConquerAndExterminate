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

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Buildings;

/// <summary>
/// Defines and evaluates the per-player count limits for regular buildings.
/// </summary>
public static class BuildingCountLimitPolicy
{
    /// <summary>
    /// Gets the maximum owned count for one building definition.
    /// </summary>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <returns>The maximum count, or <see langword="null"/> when the definition is unlimited.</returns>
    public static int? GetMaximumCount(int definitionId)
    {
        _ = BuildingDefinitionCatalog.Get(definitionId);
        if (definitionId is >= 87 and <= 89 or >= 115 and <= 120)
        {
            return null;
        }

        return definitionId is >= 81 and <= 83 or >= 99 and <= 101 ? 1 : 4;
    }

    /// <summary>
    /// Counts structures of one definition that currently occupy a player's count limit.
    /// Recycling structures release their slot immediately.
    /// </summary>
    /// <param name="map">The game map containing the structures.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <returns>The number of structures occupying a slot.</returns>
    public static int GetCurrentCount(GameMap map, int ownerId, int definitionId)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        _ = BuildingDefinitionCatalog.Get(definitionId);
        return map.Entities
            .OfType<StructureEntity>()
            .Count(structure =>
                structure.OwnerId == ownerId &&
                structure.DefinitionId == definitionId &&
                structure.State != StructureState.Recycling);
    }

    /// <summary>
    /// Determines whether a player may create another structure of one definition.
    /// </summary>
    /// <param name="map">The game map containing the existing structures.</param>
    /// <param name="ownerId">The prospective owning player identifier.</param>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <returns>Whether another structure may be created.</returns>
    public static bool CanCreate(GameMap map, int ownerId, int definitionId)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);
        int? maximumCount = GetMaximumCount(definitionId);
        if (UpgradeEffectResolver.IsFactionWideWeaponsBuilding(definitionId) &&
            map.Entities.OfType<Building>().Any(building =>
                building.OwnerId == ownerId &&
                building.State != StructureState.Recycling &&
                UpgradeEffectResolver.IsFactionWideWeaponsBuilding(building.DefinitionId)))
        {
            return false;
        }

        return maximumCount is null ||
            GetCurrentCount(map, ownerId, definitionId) < maximumCount.Value;
    }

    /// <summary>
    /// Ensures that a player may create another structure of one definition.
    /// </summary>
    /// <param name="map">The game map containing the existing structures.</param>
    /// <param name="ownerId">The prospective owning player identifier.</param>
    /// <param name="definitionId">The regular building-definition identifier.</param>
    /// <exception cref="InvalidOperationException">The building count limit has been reached.</exception>
    public static void EnsureCanCreate(GameMap map, int ownerId, int definitionId)
    {
        if (CanCreate(map, ownerId, definitionId))
        {
            return;
        }

        if (UpgradeEffectResolver.IsFactionWideWeaponsBuilding(definitionId))
        {
            throw new InvalidOperationException($"Player {ownerId} already has a weapons building.");
        }

        int maximumCount = GetMaximumCount(definitionId)!.Value;
        throw new InvalidOperationException(
            $"Player {ownerId} has reached the limit of {maximumCount} for building definition {definitionId}.");
    }
}
