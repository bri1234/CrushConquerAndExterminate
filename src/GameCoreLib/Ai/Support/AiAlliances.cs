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

namespace GameCoreLib.Ai.Support;

/// <summary>
/// Answers the alliance offers other players make to a computer player.
/// </summary>
public static class AiAlliances
{
    /// <summary>
    /// Accepts every open alliance offer the rule allows.
    /// </summary>
    /// <param name="world">The current view of the computer player.</param>
    /// <param name="commands">The command issuer of this decision.</param>
    public static void AnswerOffers(AiWorldView world, AiCommandIssuer commands)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(commands);

        foreach (AiPlayerObservation player in world.Players)
        {
            if (ShouldAccept(world, player))
            {
                commands.DeclareAlliance(player.PlayerId);
            }
        }
    }

    /// <summary>
    /// Gets whether the computer player accepts the open offer of one participant.
    /// </summary>
    /// <param name="world">The current view of the computer player.</param>
    /// <param name="offeringPlayer">The participant to decide about.</param>
    /// <returns>Whether the offer is accepted.</returns>
    public static bool ShouldAccept(AiWorldView world, AiPlayerObservation offeringPlayer)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(offeringPlayer);

        if (offeringPlayer.PlayerId == world.PlayerId ||
            offeringPlayer.IsEliminated ||
            !offeringPlayer.HasOfferedAlliance ||
            offeringPlayer.IsAllianceDeclared ||
            !offeringPlayer.CanFormAlliance)
        {
            return false;
        }

        return world.Players.Any(player =>
            player.PlayerId != offeringPlayer.PlayerId &&
            player.Relationship == AiPlayerRelationship.Enemy &&
            !player.IsEliminated);
    }
}
