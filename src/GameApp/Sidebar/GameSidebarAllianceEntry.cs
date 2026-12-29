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

using GameApp.Multiplayer;
using GameCoreLib.SpriteFiles;

namespace GameApp.Sidebar;

/// <summary>
/// Describes where the local player stands with one other player.
/// </summary>
internal enum GameSidebarAllianceStatus
{
    /// <summary>Neither player has declared an alliance.</summary>
    None,

    /// <summary>The local player has declared an alliance the other side has not answered.</summary>
    OfferSent,

    /// <summary>The other player has declared an alliance the local player has not answered.</summary>
    OfferReceived,

    /// <summary>Both players have declared the alliance.</summary>
    Allied,
}

/// <summary>
/// Describes one player tile in the alliance strip of the sidebar.
/// </summary>
/// <param name="PlayerId">The other player.</param>
/// <param name="PlayerName">The other player's lobby name.</param>
/// <param name="Faction">The other player's faction, which selects the icon.</param>
/// <param name="ColorIndex">The other player's color, which tells equal factions apart.</param>
/// <param name="Status">Where the local player stands with this player.</param>
/// <param name="IsComputer">Whether a bot controls this player.</param>
/// <param name="CanForm">Whether an alliance with this player would last.</param>
internal readonly record struct GameSidebarAllianceEntry(
    int PlayerId,
    string PlayerName,
    GameSpriteFaction Faction,
    int ColorIndex,
    GameSidebarAllianceStatus Status,
    bool IsComputer,
    bool CanForm)
{
    /// <summary>Gets whether a click on this tile could change anything.</summary>
    /// <remarks>
    /// The local player's own declaration can always be taken back. A new one needs somebody to
    /// answer it, which the bots never do, and an alliance that would last.
    /// </remarks>
    internal bool CanChange => HasDeclared || (!IsComputer && CanForm);

    /// <summary>Gets whether the local player's own declaration currently stands.</summary>
    internal bool HasDeclared => Status is GameSidebarAllianceStatus.Allied or GameSidebarAllianceStatus.OfferSent;

    /// <summary>Gets the text of the delayed popup above this tile.</summary>
    internal string HoverText => MatchText.Sanitize(ComposeHoverText());

    /// <summary>
    /// Composes the popup text of this tile.
    /// </summary>
    /// <returns>The text, which still holds the player's name as written in the lobby.</returns>
    private string ComposeHoverText()
    {
        if (Status == GameSidebarAllianceStatus.Allied)
        {
            return GameText.Format("Allied with {0} - click to end", PlayerName);
        }

        if (Status == GameSidebarAllianceStatus.OfferSent)
        {
            return GameText.Format("Alliance offered to {0} - click to withdraw", PlayerName);
        }

        if (IsComputer)
        {
            return GameText.Format("{0} accepts no alliance", PlayerName);
        }

        if (!CanForm)
        {
            return GameText.Format("No alliance with {0}: a death match has one winner", PlayerName);
        }

        return Status == GameSidebarAllianceStatus.OfferReceived
            ? GameText.Format("{0} offers an alliance - click to accept", PlayerName)
            : GameText.Format("Offer an alliance to {0}", PlayerName);
    }
}
