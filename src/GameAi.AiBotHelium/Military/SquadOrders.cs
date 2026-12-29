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

using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Military;

/// <summary>Issues simulation commands for Helium squads.</summary>
internal static class SquadOrders
{
    /// <summary>Time an attacking squad retains its target.</summary>
    public const int AttackCooldownTicks = 4 * GameRules.TicksPerSecond;

    /// <summary>Orders a squad to attack its target.</summary>
    /// <remarks>
    /// Nothing happens without a target, during the cooldown of an attacking squad, or when the last
    /// command already went to the target. Otherwise the members attack the target, the squad
    /// remembers the threat value and starts a cooldown of 4 s.
    /// </remarks>
    /// <param name="squad">The squad.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="threatValue">The enemy damage the squad faces, kept for merges.</param>
    /// <param name="currentTick">The tick of the decision.</param>
    /// <returns>Whether the squad attacks: a new command went out or the cooldown runs.</returns>
    public static bool Attack(Squad squad, AiCommandIssuer commands, int threatValue, int currentTick)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(commands);

        if (squad.TargetId is not Guid targetId)
        {
            return false;
        }

        if (squad.State == SquadState.Attacking && currentTick < squad.CooldownEndTick)
        {
            return true;
        }

        if (squad.CommandTargetId == targetId || !commands.AttackGroup(squad.Members, targetId).Accepted)
        {
            return false;
        }

        squad.ClearRoute();
        squad.ThreatValue = threatValue;
        squad.State = SquadState.Attacking;
        squad.CommandTargetId = targetId;
        squad.CooldownEndTick = currentTick + AttackCooldownTicks;
        return true;
    }

    /// <summary>Sends a squad along its route to the specified stop.</summary>
    /// <param name="squad">The squad.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="stop">The tile the route ends on.</param>
    /// <param name="pathId">The new identifier of the route.</param>
    /// <param name="state">The state while the route lasts, advancing or retreating.</param>
    /// <returns>Whether the command went out.</returns>
    public static bool FollowRoute(Squad squad, AiCommandIssuer commands, Point stop, uint pathId, SquadState state)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(commands);

        if (!commands.AppendRouteWaypointGroup(squad.Members, AiGeometry.GetPosition(stop), pathId).Accepted)
        {
            return false;
        }

        squad.StartRoute(pathId, stop, state);
        return true;
    }

    /// <summary>Follows the first member of a populated retreat target, refreshing movement when its tile changes.</summary>
    /// <param name="squad">The retreating squad.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="targetId">The first member of the target squad.</param>
    /// <param name="stop">The target member's current tile.</param>
    /// <returns>Whether the squad follows the target, including an unchanged accepted destination.</returns>
    public static bool FollowUnit(Squad squad, AiCommandIssuer commands, Guid targetId, Point stop)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(commands);

        if (squad.FollowTargetId == targetId && squad.RouteStop == stop)
        {
            return true;
        }

        if (!commands.MoveGroup(squad.Members, AiGeometry.GetPosition(stop)).Accepted)
        {
            return false;
        }

        squad.StartFollowing(targetId, stop);
        return true;
    }

    /// <summary>Retreats to an empty target's center, replacing an obsolete route rather than queuing another destination.</summary>
    /// <param name="squad">The retreating squad.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="stop">The empty target squad's center.</param>
    /// <param name="pathId">The new route identifier.</param>
    /// <returns>Whether the squad has a route to the requested stop.</returns>
    public static bool RetreatToPoint(Squad squad, AiCommandIssuer commands, Point stop, uint pathId)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(commands);

        if (squad.PathId != 0)
        {
            if (squad.RouteStop == stop)
            {
                squad.State = SquadState.Retreating;
                return true;
            }

            if (commands.RemainingBudget < 2 || !commands.MoveGroup(squad.Members, AiGeometry.GetPosition(stop)).Accepted)
            {
                return false;
            }

            squad.ClearRoute();
        }

        return FollowRoute(squad, commands, stop, pathId, SquadState.Retreating);
    }

    /// <summary>Hands the route of a squad to the members that joined it on the way.</summary>
    /// <param name="squad">The squad.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    public static void RouteNewMembers(Squad squad, AiCommandIssuer commands)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(commands);

        if (squad.UnroutedMembers.Count == 0 || commands.RemainingBudget == 0)
        {
            return;
        }

        bool accepted = squad.FollowTargetId is not null
            ? commands.MoveGroup(squad.UnroutedMembers, AiGeometry.GetPosition(squad.RouteStop)).Accepted
            : squad.PathId != 0 && commands.AppendRouteWaypointGroup(squad.UnroutedMembers,
                AiGeometry.GetPosition(squad.RouteStop), squad.PathId).Accepted;
        if (accepted)
        {
            squad.MarkMembersRouted();
        }
    }

    /// <summary>Sends a squad to the gathering point.</summary>
    /// <param name="squad">The squad.</param>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="gatheringPoint">The tile of the gathering point.</param>
    /// <returns>Whether the command went out.</returns>
    public static bool ReturnHome(Squad squad, AiCommandIssuer commands, Point gatheringPoint)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(commands);

        if (!commands.MoveGroup(squad.Members, AiGeometry.GetPosition(gatheringPoint)).Accepted)
        {
            return false;
        }

        squad.ClearRoute();
        squad.CommandTargetId = null;
        return true;
    }
}
