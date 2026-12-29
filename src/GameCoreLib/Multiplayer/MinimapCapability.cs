/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Resolves what the minimap may show one player, from that player's weapons research level.
/// </summary>
public static class MinimapCapability
{
    /// <summary>The weapons research level that unlocks the minimap.</summary>
    public const int MinimumWeaponsUpgradeLevel = 1;

    /// <summary>The weapons research level that adds enemy contacts to the minimap.</summary>
    public const int EnemyContactWeaponsUpgradeLevel = 2;

    /// <summary>
    /// Determines whether a player may open the minimap at all.
    /// </summary>
    /// <param name="map">The current game map.</param>
    /// <param name="playerId">The observing player's identifier.</param>
    /// <returns>Whether the minimap is unlocked.</returns>
    public static bool IsAvailable(GameMap map, int playerId) =>
        WeaponsBuildingLevel.Get(map, playerId) >= MinimumWeaponsUpgradeLevel;

    /// <summary>
    /// Determines whether the minimap also shows entities of other players.
    /// </summary>
    /// <param name="map">The current game map.</param>
    /// <param name="playerId">The observing player's identifier.</param>
    /// <returns>Whether enemy contacts are drawn.</returns>
    public static bool ShowsEnemyContacts(GameMap map, int playerId) =>
        WeaponsBuildingLevel.Get(map, playerId) >= EnemyContactWeaponsUpgradeLevel;
}
