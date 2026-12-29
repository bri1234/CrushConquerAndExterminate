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
using GameCoreLib.Entity;
using GameCoreLib.Production;

namespace GameCoreLib.Map;

/// <summary>
/// Identifies a level player and the faction-specific color used for that player's entities.
/// </summary>
public sealed class GamePlayer
{
    /// <summary>
    /// Creates a player definition.
    /// </summary>
    /// <param name="id">The non-negative identifier referenced by entities.</param>
    /// <param name="faction">The player's faction.</param>
    /// <param name="colorIndex">The zero-based CCS player-color index.</param>
    /// <param name="resources">The initial resource units for a playable faction.</param>
    /// <param name="maximumTechnologyLevel">The match technology cap.</param>
    public GamePlayer(
        int id,
        GameSpriteFaction faction,
        int colorIndex,
        int resources = 0,
        int maximumTechnologyLevel = UpgradeEffectResolver.MaximumUpgradeLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        if (!Enum.IsDefined(faction))
        {
            throw new ArgumentOutOfRangeException(nameof(faction));
        }

        if ((uint)colorIndex >= GameRules.PlayerColorCount)
        {
            throw new ArgumentOutOfRangeException(nameof(colorIndex));
        }

        Id = id;
        Faction = faction;
        ColorIndex = colorIndex;
        ProductionState = faction is GameSpriteFaction.Remnants or
            GameSpriteFaction.Ashborn or GameSpriteFaction.Mechanoids
            ? new PlayerProductionState(id, faction, resources, maximumTechnologyLevel)
            : null;
    }

    /// <summary>Gets the identifier referenced by <see cref="GameEntity.OwnerId"/>.</summary>
    public int Id
    {
        get;
    }

    /// <summary>Gets the faction used to validate faction-specific sprites.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the zero-based CCS player-color index.</summary>
    public int ColorIndex
    {
        get;
    }

    /// <summary>Gets mutable economy and faction-wide technology state for playable factions.</summary>
    public PlayerProductionState? ProductionState
    {
        get;
    }
}
