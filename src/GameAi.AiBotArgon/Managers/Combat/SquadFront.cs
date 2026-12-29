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

using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Spreads a squad across its direction of attack for the last part of its route.</summary>
/// <remarks>
/// A squad that drives to one tile arrives in a column, and only its first units reach the enemy (see
/// <see cref="Squad.RetreatRatio"/>). From the assembly point on, the members therefore drive in up to
/// <see cref="MaximumLanes"/> parallel lanes, <see cref="LaneSpacingInTiles"/> apart, each with a group order of its own.
/// A member's lane depends on where it stands across the direction of attack, so that the lanes do not cross and it
/// keeps its lane until the squad gathers again. A lane whose tile beside a waypoint is blocked or lies behind an
/// obstacle, such as across a cliff, drives to the waypoint itself, so that a narrow passage closes the front.
/// </remarks>
internal sealed class SquadFront
{
    /// <summary>The distance between two lanes.</summary>
    internal const int LaneSpacingInTiles = 4;

    /// <summary>The most lanes of a squad; an odd number, so that the middle lane follows the route.</summary>
    internal const int MaximumLanes = 5;

    /// <summary>The members per lane.</summary>
    private const int UnitsPerLane = 8;

    /// <summary>The path cost of one tile.</summary>
    private const int CostPerTile = 10;

    /// <summary>How many times its straight distance a lane's tile may cost from the waypoint.</summary>
    private const int LaneDetourFactor = 2;

    private readonly Dictionary<Guid, int> _laneOfUnit = [];
    private readonly Dictionary<int, SquadOrders> _laneOrders = [];

    /// <summary>The destination of every lane at the current waypoint, by lane.</summary>
    private Dictionary<int, Point> _destinations = [];

    /// <summary>The waypoint the destinations were found for, or null.</summary>
    private Point? _destinationWaypoint;

    /// <summary>The unit vector across the direction of attack.</summary>
    private (double X, double Y) _across = (1, 0);

    /// <summary>Gets whether the members have their lanes.</summary>
    internal bool IsFormed => _laneOfUnit.Count > 0;

    /// <summary>Gives every member its lane.</summary>
    /// <param name="members">The squad's members.</param>
    /// <param name="assembly">The assembly point, from which the direction of attack starts.</param>
    /// <param name="target">The squad's target.</param>
    internal void Form(IReadOnlyList<AiMobileObservation> members, Point assembly, Point target)
    {
        Clear();
        double deltaX = target.X - assembly.X;
        double deltaY = target.Y - assembly.Y;
        double length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
        _across = length > 0 ? (-deltaY / length, deltaX / length) : (1, 0);

        // An odd number of lanes, from one up to the maximum.
        int lanes = Math.Min(MaximumLanes, ((members.Count + UnitsPerLane / 2) / UnitsPerLane) | 1);
        AiMobileObservation[] ordered = [.. members
            .OrderBy(member => Across(AiGeometry.GetTile(member.Position)))
            .ThenBy(member => member.Id)];
        for (int index = 0; index < ordered.Length; index++)
        {
            _laneOfUnit[ordered[index].Id] = index * lanes / ordered.Length - lanes / 2;
        }
    }

    /// <summary>Forgets the lanes.</summary>
    internal void Clear()
    {
        _laneOfUnit.Clear();
        _laneOrders.Clear();
        _destinationWaypoint = null;
    }

    /// <summary>Lets the next move orders go out at once.</summary>
    internal void ResetMove()
    {
        foreach (SquadOrders orders in _laneOrders.Values)
        {
            orders.ResetMove();
        }
    }

    /// <summary>Sends every lane to its tile beside a waypoint.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="members">The squad's members.</param>
    /// <param name="waypoint">The waypoint.</param>
    internal void Move(DecisionContext context, IReadOnlyList<AiMobileObservation> members, Point waypoint)
    {
        FindDestinations(context, members, waypoint);
        foreach (IGrouping<int, AiMobileObservation> lane in members.GroupBy(LaneOf).OrderBy(lane => lane.Key))
        {
            if (!_laneOrders.TryGetValue(lane.Key, out SquadOrders? orders))
            {
                _laneOrders[lane.Key] = orders = new SquadOrders();
            }

            orders.Move(context, [.. lane], _destinations[lane.Key]);
        }
    }

    /// <summary>Gets how far the first and the last member are from their lanes' tiles beside a waypoint.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="members">The nonempty members.</param>
    /// <param name="waypoint">The waypoint.</param>
    /// <returns>The distances of the nearest and the farthest member in tiles.</returns>
    internal (int Leader, int Last) MeasureProgress(DecisionContext context, IReadOnlyList<AiMobileObservation> members,
        Point waypoint)
    {
        FindDestinations(context, members, waypoint);
        int[] distances = [.. members.Select(member => Distance(AiGeometry.GetTile(member.Position),
            _destinations[LaneOf(member)]))];
        return (distances.Min(), distances.Max());
    }

    /// <summary>Finds the tile of every lane beside a waypoint, once per waypoint.</summary>
    private void FindDestinations(DecisionContext context, IReadOnlyList<AiMobileObservation> members, Point waypoint)
    {
        if (_destinationWaypoint == waypoint)
        {
            return;
        }

        int[] lanes = [.. members.Select(LaneOf).Distinct().Order()];
        Point[] tiles = [.. lanes.Select(lane => Beside(waypoint, lane))];
        int widest = lanes.Max(Math.Abs) * LaneSpacingInTiles;
        int?[] costs = context.World.CreateSpatialQueries(ignoreFogOfWar: true)
            .FindPathCosts(members[0].DefinitionId, waypoint, widest * CostPerTile * LaneDetourFactor, tiles);
        _destinations = [];
        for (int index = 0; index < lanes.Length; index++)
        {
            int limit = Math.Abs(lanes[index]) * LaneSpacingInTiles * CostPerTile * LaneDetourFactor;
            _destinations[lanes[index]] = costs[index] <= limit ? tiles[index] : waypoint;
        }

        _destinationWaypoint = waypoint;
    }

    /// <summary>Gets a member's lane; a unit that joined later drives in the middle.</summary>
    private int LaneOf(AiMobileObservation member) => _laneOfUnit.GetValueOrDefault(member.Id);

    /// <summary>Gets the tile of a lane beside a waypoint.</summary>
    private Point Beside(Point waypoint, int lane) =>
        new((int)Math.Round(waypoint.X + _across.X * lane * LaneSpacingInTiles),
            (int)Math.Round(waypoint.Y + _across.Y * lane * LaneSpacingInTiles));

    /// <summary>Gets a tile's position across the direction of attack.</summary>
    private double Across(Point tile) => tile.X * _across.X + tile.Y * _across.Y;

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
