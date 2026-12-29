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

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Describes one persisted player and the palette selection used by owned entities.
/// </summary>
internal sealed class PlayerDocument
{
    /// <summary>Gets or sets the player identifier.</summary>
    public int? Id
    {
        get; set;
    }

    /// <summary>Gets or sets the player's faction.</summary>
    public GameSpriteFaction? Faction
    {
        get; set;
    }

    /// <summary>Gets or sets the zero-based CCS player-color index.</summary>
    public int? ColorIndex
    {
        get; set;
    }

    /// <summary>Gets or sets the player's current resource units.</summary>
    public int? Resources
    {
        get; set;
    }

    /// <summary>Gets or sets cumulative resource credits since match start.</summary>
    public long? EarnedResources
    {
        get; set;
    }

    /// <summary>Gets or sets kills of entities owned by other players.</summary>
    public int? Kills
    {
        get; set;
    }

    /// <summary>Gets or sets losses of owned entities.</summary>
    public int? Losses
    {
        get; set;
    }

    /// <summary>Gets or sets kills of this player's own entities.</summary>
    public int? FriendlyFireKills
    {
        get; set;
    }

    /// <summary>Gets or sets losses caused by crushing.</summary>
    public int? CrushedLosses
    {
        get; set;
    }

    /// <summary>Gets or sets the match technology cap.</summary>
    public int? MaximumTechnologyLevel
    {
        get; set;
    }
}
