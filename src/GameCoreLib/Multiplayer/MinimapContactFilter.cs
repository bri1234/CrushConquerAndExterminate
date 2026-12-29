/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;

namespace GameCoreLib.Multiplayer;

/// <summary>
/// Decides which entities the minimap draws a coloured dot for.
/// </summary>
public static class MinimapContactFilter
{
    /// <summary>The owner identifier of entities that belong to no player.</summary>
    public const int NeutralOwnerId = 0;

    /// <summary>
    /// Determines whether one entity is drawn on an observing player's minimap.
    /// </summary>
    /// <param name="entity">The entity a dot is considered for.</param>
    /// <param name="observerPlayerId">The player looking at the minimap.</param>
    /// <param name="showsEnemyContacts">Whether the observer's research shows enemies.</param>
    /// <param name="fog">The deterministic visibility of the running match.</param>
    /// <param name="match">The current player and team relationships.</param>
    /// <param name="hasLongRangeRadar">Detect mobile contacts outside line of sight.</param>
    /// <returns>Whether the entity gets a dot.</returns>
    public static bool IsContactVisible(
        GameEntity entity,
        int observerPlayerId,
        bool showsEnemyContacts,
        FogOfWarState fog,
        MultiplayerMatchState match,
        bool hasLongRangeRadar = false)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(fog);
        ArgumentNullException.ThrowIfNull(match);
        if (entity is not DamageableEntity damageable ||
            damageable.IsDestroyed ||
            damageable.OwnerId == NeutralOwnerId ||
            damageable is MobileEntity { IsLoaded: true })
        {
            return false;
        }

        if (match.AreAllied(observerPlayerId, damageable.OwnerId))
        {
            return true;
        }

        return showsEnemyContacts &&
            !damageable.IsHiddenFromEnemyMinimap &&
            ((hasLongRangeRadar && damageable is MobileEntity) ||
                fog.IsEntityVisible(observerPlayerId, damageable, match));
    }
}
