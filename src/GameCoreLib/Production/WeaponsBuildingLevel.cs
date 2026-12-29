/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Production;

/// <summary>Finds the building that owns a player's weapons research level.</summary>
public static class WeaponsBuildingLevel
{
    /// <summary>Gets the current level, or zero without an operational weapons building.</summary>
    /// <param name="map">The map containing the player's buildings.</param>
    /// <param name="playerId">The owning player.</param>
    /// <returns>The level stored on the operational weapons building.</returns>
    public static int Get(GameMap map, int playerId) => Find(map, playerId)?.UpgradeLevel ?? 0;

    /// <summary>Gets the current level from detached structure observations.</summary>
    /// <param name="structures">The observed structures.</param>
    /// <param name="playerId">The owning player.</param>
    /// <returns>The observed operational weapons building's level, or zero.</returns>
    public static int Get(IEnumerable<AiStructureObservation> structures, int playerId)
    {
        ArgumentNullException.ThrowIfNull(structures);
        return structures.Where(structure =>
                structure.OwnerId == playerId &&
                structure.State == StructureState.Operational &&
                UpgradeEffectResolver.IsFactionWideWeaponsBuilding(structure.DefinitionId))
            .Select(structure => structure.UpgradeLevel)
            .SingleOrDefault();
    }

    /// <summary>Finds the one operational weapons building owned by a player.</summary>
    /// <param name="map">The map containing the player's buildings.</param>
    /// <param name="playerId">The owning player.</param>
    /// <returns>The building, or null when none is operational.</returns>
    public static Building? Find(GameMap map, int playerId)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.Entities.OfType<Building>().SingleOrDefault(building =>
            building.OwnerId == playerId &&
            building.State == StructureState.Operational &&
            UpgradeEffectResolver.IsFactionWideWeaponsBuilding(building.DefinitionId));
    }

    /// <summary>Rejects maps with multiple active weapons buildings for one player.</summary>
    /// <param name="map">The map to validate.</param>
    internal static void ValidateUnique(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var owners = new HashSet<int>();
        foreach (Building building in map.Entities.OfType<Building>())
        {
            if (building.State != StructureState.Recycling &&
                UpgradeEffectResolver.IsFactionWideWeaponsBuilding(building.DefinitionId) &&
                !owners.Add(building.OwnerId))
            {
                throw new InvalidDataException($"Player {building.OwnerId} has multiple weapons buildings.");
            }
        }
    }
}
