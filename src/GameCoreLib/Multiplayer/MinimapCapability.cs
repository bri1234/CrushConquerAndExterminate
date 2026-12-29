/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Multiplayer;

/// <summary>Separates headquarters cartography from weapons building radar.</summary>
public static class MinimapCapability
{
    /// <summary>Returns the best operational headquarters level across all owned camps.</summary>
    public static int GetMapLevel(GameMap map, int playerId)
    {
        int level = 0;
        foreach (GameEntity entity in map.Entities)
        {
            if (entity is Building { DefinitionId: >= 72 and <= 74, State: StructureState.Operational } building &&
                building.OwnerId == playerId)
            {
                level = Math.Max(level, building.UpgradeLevel);
            }
        }

        return level;
    }

    /// <summary>The first headquarters upgrade unlocks the map.</summary>
    public static bool IsAvailable(GameMap map, int playerId) => GetMapLevel(map, playerId) > 0;

    /// <summary>The second weapons upgrade adds visible enemy contacts.</summary>
    public static bool ShowsEnemyContacts(GameMap map, int playerId) =>
        WeaponsBuildingLevel.Get(map, playerId) >= 2;
}
