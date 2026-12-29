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

using GameAi.AiBotHelium.Knowledge;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotHelium.Military;

/// <summary>Describes the states of a squad.</summary>
internal enum SquadState
{
    /// <summary>The squad waits for its next task.</summary>
    Ready = 0,

    /// <summary>A fixed squad at rest.</summary>
    Resting = 1,

    /// <summary>The squad drives to its target region.</summary>
    Advancing = 2,

    /// <summary>The squad attacks its target.</summary>
    Attacking = 3,

    /// <summary>The squad escorts a protected object.</summary>
    Escorting = 5,

    /// <summary>The squad covers a retreat and fights on.</summary>
    RearGuard = 6,

    /// <summary>The squad retreats.</summary>
    Retreating = 7,
}

/// <summary>Coordinates units that act as a group.</summary>
/// <param name="keepsWhenEmpty">Whether the squad lives on without members (group flag 1).</param>
/// <param name="isAirGroup">Whether the squad is an air group with its own target choice (group flag 2).</param>
internal sealed class Squad(bool keepsWhenEmpty, bool isAirGroup = false)
{
    /// <summary>Gets or sets the technician protected by a bunker escort.</summary>
    public Guid? ProtectedTargetId { get; set; }

    private readonly List<Guid> _members = [];
    private readonly List<Guid> _unroutedMembers = [];

    /// <summary>The tick at which <see cref="RecentApproachMomentum"/> was taken.</summary>
    private int _recentMomentumTick;

    /// <summary>Gets whether the squad lives on without members, as the fixed groups do.</summary>
    public bool KeepsWhenEmpty => keepsWhenEmpty;

    /// <summary>Gets whether the squad is an air group.</summary>
    public bool IsAirGroup => isAirGroup;

    /// <summary>Gets the members in the order they joined.</summary>
    public IReadOnlyList<Guid> Members => _members;

    /// <summary>Gets the number of members.</summary>
    public int Count => _members.Count;

    /// <summary>Gets or sets the state.</summary>
    public SquadState State
    {
        get;
        set;
    } = keepsWhenEmpty ? SquadState.Resting : SquadState.Ready;

    /// <summary>Gets or sets the enemy damage at the last command for use in merge decisions.</summary>
    public int ThreatValue
    {
        get;
        set;
    }

    /// <summary>Gets or sets the object the last attack command went to.</summary>
    public Guid? CommandTargetId
    {
        get;
        set;
    }

    /// <summary>Gets or sets the tick before which an attacking squad keeps its target.</summary>
    public int CooldownEndTick
    {
        get;
        set;
    }

    /// <summary>Gets or sets the identifier of the route the members drive, 0 without a route.</summary>
    public uint PathId
    {
        get;
        set;
    }

    /// <summary>Gets or sets the tile the route ends on.</summary>
    public Point RouteStop
    {
        get;
        set;
    }

    /// <summary>Gets or sets the first member of the retreat target that this squad follows.</summary>
    public Guid? FollowTargetId
    {
        get;
        set;
    }

    /// <summary>Gets or sets the tick from which a retreating squad searches its retreat target again.</summary>
    public int NextRetreatSearchTick
    {
        get;
        set;
    }

    /// <summary>Gets members that joined during travel and still need the route.</summary>
    public IReadOnlyList<Guid> UnroutedMembers => _unroutedMembers;

    /// <summary>Gets or sets the center tile of the members.</summary>
    public Point Center
    {
        get;
        set;
    }

    /// <summary>Gets or sets the region with the most members, 0 without members.</summary>
    public int MainRegionId
    {
        get;
        set;
    }

    /// <summary>Gets or sets the profile of the members.</summary>
    public CombatProfile Forces
    {
        get;
        set;
    } = new();

    /// <summary>Gets or sets the profile of the enemies within the squad's radius.</summary>
    public CombatProfile EnemyForces
    {
        get;
        set;
    } = new();

    /// <summary>Gets or sets the chosen target, or null.</summary>
    public Guid? TargetId
    {
        get;
        set;
    }

    /// <summary>Gets or sets the tile of the chosen target.</summary>
    public Point TargetTile
    {
        get;
        set;
    }

    /// <summary>Gets or sets how fast the enemies within the radius approach.</summary>
    public long ApproachMomentum
    {
        get;
        set;
    }

    /// <summary>Gets the largest approach momentum within about the last 4 s.</summary>
    /// <remarks>
    /// CCE units stop while they fire, so the momentum of pursuing enemies collapses in the decision
    /// in which their fire makes the squad retreat. The rear guard therefore looks at this value
    /// instead of the momentum of the moment.
    /// </remarks>
    public long RecentApproachMomentum
    {
        get;
        private set;
    }

    /// <summary>Gets or sets whether a member was hit within the last 4 s.</summary>
    public bool WasRecentlyHit
    {
        get;
        set;
    }

    /// <summary>Gets or sets whether a member can attack aircraft.</summary>
    public bool CanAttackAircraft
    {
        get;
        set;
    }

    /// <summary>Gets or sets the movement bits of all members joined.</summary>
    public int AnyMovementMask
    {
        get;
        set;
    }

    /// <summary>Gets or sets the movement bits every member shares.</summary>
    public int CommonMovementMask
    {
        get;
        set;
    }

    /// <summary>Gets or sets the largest sight or weapon range of the members in tiles.</summary>
    public int RadiusInTiles
    {
        get;
        set;
    }

    /// <summary>Adds a member.</summary>
    /// <param name="unitId">The unit.</param>
    public void Add(Guid unitId) => _members.Add(unitId);

    /// <summary>Removes a member.</summary>
    /// <param name="unitId">The unit.</param>
    /// <returns>Whether the unit was a member.</returns>
    public bool Remove(Guid unitId)
    {
        _unroutedMembers.Remove(unitId);
        return _members.Remove(unitId);
    }

    /// <summary>Removes every member that is no longer alive.</summary>
    /// <param name="isAlive">Returns whether a unit is still alive.</param>
    public void RemoveDead(Func<Guid, bool> isAlive)
    {
        _members.RemoveAll(unitId => !isAlive(unitId));
        _unroutedMembers.RemoveAll(unitId => !isAlive(unitId));
    }

    /// <summary>Transfers all members to another squad.</summary>
    /// <remarks>While the other squad drives a route, the members wait there for it.</remarks>
    /// <param name="destination">The squad that takes the members.</param>
    public void MoveMembersTo(Squad destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        destination._members.AddRange(_members);
        if (destination.PathId != 0 || destination.FollowTargetId is not null)
        {
            destination._unroutedMembers.AddRange(_members);
        }

        _members.Clear();
        _unroutedMembers.Clear();
    }

    /// <summary>Starts a route: every member drives it, so none waits for it any longer.</summary>
    /// <param name="pathId">The identifier of the route.</param>
    /// <param name="stop">The tile the route ends on.</param>
    /// <param name="state">The state while the route lasts, advancing or retreating.</param>
    public void StartRoute(uint pathId, Point stop, SquadState state)
    {
        PathId = pathId;
        RouteStop = stop;
        State = state;
        CommandTargetId = null;
        FollowTargetId = null;
        _unroutedMembers.Clear();
    }

    /// <summary>Starts following a retreat target through refreshed CCE group movement commands.</summary>
    /// <param name="targetId">The first member of the target squad.</param>
    /// <param name="stop">The target's current tile.</param>
    public void StartFollowing(Guid targetId, Point stop)
    {
        StartRoute(0, stop, SquadState.Retreating);
        FollowTargetId = targetId;
    }

    /// <summary>Forgets the route, because it has ended or another command replaced it.</summary>
    public void ClearRoute()
    {
        PathId = 0;
        FollowTargetId = null;
        _unroutedMembers.Clear();
    }

    /// <summary>Marks the members that waited for the route as having received it.</summary>
    public void MarkMembersRouted() => _unroutedMembers.Clear();

    /// <summary>
    /// Keeps the approach momentum of the decision as <see cref="RecentApproachMomentum"/> when it
    /// is at least as large, or when the kept one is older than 4 s.
    /// </summary>
    /// <param name="currentTick">The tick of the decision.</param>
    public void RememberApproachMomentum(int currentTick)
    {
        if (ApproachMomentum >= RecentApproachMomentum || currentTick - _recentMomentumTick > DamageMemory.RecentHitTicks)
        {
            RecentApproachMomentum = ApproachMomentum;
            _recentMomentumTick = currentTick;
        }
    }
}
