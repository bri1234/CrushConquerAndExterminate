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

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Issues the group orders of a group of units and keeps them from going out again too often.</summary>
/// <remarks>
/// A move order goes out again only to units outside the arrival radius that drive elsewhere, and then at most every
/// <see cref="RepeatMoveTicks"/>. Arrived members keep their places while newcomers receive free formation slots.
/// A unit that drives to or stands on the formation tile an earlier order to the same destination gave it counts as
/// arrived as well, also outside the arrival radius: a large army fills tiles beyond it, and such a unit would get
/// the same far tile again every few seconds.
/// A member that attacks something else gets its attack order again at most every
/// <see cref="RepeatAttackTicks"/>. Members that attack the same target share one group order.
/// <para>
/// The combat manager decides last, so in a large fight the earlier managers may have used most of the command budget.
/// The orders then go out only while budget is left, the attack orders in the targets' order of importance; the rest
/// follow in the next decision, instead of being refused by the game.
/// </para>
/// </remarks>
internal sealed class SquadOrders
{
    /// <summary>How long a move order rests before units driving elsewhere get it again.</summary>
    private const int RepeatMoveTicks = 5 * GameRules.TicksPerSecond;

    /// <summary>How long an attack order rests before a member that attacks something else gets it again.</summary>
    private const int RepeatAttackTicks = 3 * GameRules.TicksPerSecond;

    private readonly Dictionary<Guid, int> _attackTicks = [];

    /// <summary>The destination of the last accepted move order, or null.</summary>
    private Point? _moveDestination;

    /// <summary>The tick of the last accepted move order.</summary>
    private int _moveTick;

    /// <summary>The formation tile each unit received from the orders to the current destination.</summary>
    private readonly Dictionary<Guid, Point> _slots = [];

    /// <summary>The units of the last accepted move order, whose formation tiles are read in the next decision.</summary>
    private readonly HashSet<Guid> _ordered = [];

    /// <summary>Lets the next move order go out at once, also to the same destination.</summary>
    internal void ResetMove() => _moveDestination = null;

    /// <summary>Moves the group to a new destination, repeating orders only for stragglers.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="units">The units to move.</param>
    /// <param name="destination">The destination tile.</param>
    /// <param name="arrivalRadiusInTiles">The radius in which members count as arrived or already heading here.</param>
    internal void Move(DecisionContext context, IReadOnlyList<AiMobileObservation> units, Point destination,
        int arrivalRadiusInTiles = 2)
    {
        if (units.Count == 0 || context.Commands.RemainingBudget == 0)
        {
            return;
        }

        bool isNew = _moveDestination != destination;
        if (isNew)
        {
            _slots.Clear();
            _ordered.Clear();
        }

        RecordSlots(units);
        if (!isNew && context.CurrentTick - _moveTick < RepeatMoveTicks)
        {
            return;
        }

        IReadOnlyList<AiMobileObservation> movers = isNew
            ? units
            : units.Where(unit => !IsPlaced(unit, destination, arrivalRadiusInTiles)).ToArray();
        if (movers.Count == 0)
        {
            return;
        }

        if (context.Commands.MoveGroup(movers.Select(unit => unit.Id), AiGeometry.GetPosition(destination)).Accepted)
        {
            _moveDestination = destination;
            _moveTick = context.CurrentTick;
            _ordered.UnionWith(movers.Select(unit => unit.Id));
        }
    }

    /// <summary>Checks whether a unit stands at a destination, within a radius or on its formation tile there.</summary>
    /// <param name="unit">The unit.</param>
    /// <param name="destination">The destination.</param>
    /// <param name="arrivalRadiusInTiles">The radius around the destination.</param>
    /// <returns>Whether the unit has arrived.</returns>
    internal bool HasArrived(AiMobileObservation unit, Point destination, int arrivalRadiusInTiles)
    {
        Point position = AiGeometry.GetTile(unit.Position);
        return Distance(position, destination) <= arrivalRadiusInTiles || _moveDestination == destination &&
            _slots.TryGetValue(unit.Id, out Point slot) && Distance(position, slot) <= 1;
    }

    /// <summary>Remembers the formation tiles the last accepted order gave its units.</summary>
    /// <remarks>The game assigns the tiles when it executes the order, so they are read in the next decision.</remarks>
    /// <param name="units">The units of the current decision.</param>
    private void RecordSlots(IReadOnlyList<AiMobileObservation> units)
    {
        foreach (AiMobileObservation unit in units.Where(unit => _ordered.Remove(unit.Id)))
        {
            _slots[unit.Id] = AiGeometry.GetTile(unit.Destination);
        }
    }

    /// <summary>Checks whether a unit stands at or drives to the destination or to its formation tile there.</summary>
    /// <param name="unit">The unit.</param>
    /// <param name="destination">The group destination.</param>
    /// <param name="arrivalRadiusInTiles">The radius in which a unit counts as arrived or already heading here.</param>
    /// <returns>Whether the unit needs no new order.</returns>
    private bool IsPlaced(AiMobileObservation unit, Point destination, int arrivalRadiusInTiles)
    {
        Point position = AiGeometry.GetTile(unit.Position);
        Point heading = AiGeometry.GetTile(unit.Destination);
        if (Distance(position, destination) <= arrivalRadiusInTiles ||
            Distance(heading, destination) <= arrivalRadiusInTiles)
        {
            return true;
        }

        return _slots.TryGetValue(unit.Id, out Point slot) && (heading == slot || Distance(position, slot) <= 1);
    }

    /// <summary>Chooses targets from each member's firing position and issues one group order per target.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="members">The attacking units.</param>
    /// <param name="candidates">The targets in attack order.</param>
    internal void Attack(DecisionContext context, IReadOnlyList<AiMobileObservation> members,
        IReadOnlyList<SquadTarget> candidates)
    {
        var groups = new Dictionary<Guid, List<Guid>>();
        foreach (AiMobileObservation member in members)
        {
            if (_attackTicks.TryGetValue(member.Id, out int attackTick) &&
                context.CurrentTick - attackTick < RepeatAttackTicks ||
                SquadTargeting.ChooseFor(member, candidates, context.World.Spatial) is not { } target ||
                member.TargetEntityId == target.Id)
            {
                continue;
            }

            if (!groups.TryGetValue(target.Id, out List<Guid>? group))
            {
                groups[target.Id] = group = [];
            }

            group.Add(member.Id);
        }

        foreach (SquadTarget target in candidates)
        {
            if (context.Commands.RemainingBudget == 0)
            {
                return;
            }

            if (groups.Remove(target.Id, out List<Guid>? group) &&
                context.Commands.AttackGroup(group, target.Id).Accepted)
            {
                group.ForEach(memberId => _attackTicks[memberId] = context.CurrentTick);
            }
        }
    }

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
