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

using GameCoreLib.Actions;
using GameCoreLib.Navigation;
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Entity;

/// <summary>
/// Provides common movement state for mobile game entities.
/// </summary>
public abstract class MobileEntity : DamageableEntity
{
    /// <summary>Gets the activation deadline of a dormant level unit, or null while active.</summary>
    public int? ActivationTick { get; private set; }

    /// <summary>Gets whether enemies in sight may wake the unit before its deadline.</summary>
    public bool WakeOnEnemySight { get; private set; }

    /// <summary>Gets whether this unit waits for its level activation.</summary>
    public bool IsDormant => ActivationTick.HasValue;

    /// <summary>Places a level unit in dormancy until its absolute simulation deadline.</summary>
    /// <param name="activationTick">The simulation tick at which activation is allowed.</param>
    /// <param name="wakeOnEnemySight">Whether MULTI-style enemy detection can activate it sooner.</param>
    public void SetDormant(int activationTick, bool wakeOnEnemySight = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(activationTick);
        if (IsLoaded || IsPreparingSuicide || LeavingProducerTicks > 0)
        {
            throw new InvalidOperationException("A unit cannot become dormant during transport, producer exit, or suicide preparation.");
        }

        CancelActionAndMovement();
        ClearRoute();
        ActivationTick = activationTick;
        WakeOnEnemySight = wakeOnEnemySight;
    }

    /// <summary>Releases a dormant unit for normal movement, combat, and AI inventory.</summary>
    internal void Activate()
    {
        ActivationTick = null;
        WakeOnEnemySight = false;
    }

    /// <summary>The body angle a unit turns to before setting off its own charge.</summary>
    /// <remarks>
    /// The preparation is a direct sequence with a single facing, so the unit is turned south
    /// rather than left pointing wherever it happened to walk in from.
    /// </remarks>
    private const byte SuicidePreparationBodyAngle = 0x80;

    /// <summary>
    /// The distance in tiles by which the destination of an action may move before the route to it is searched again.
    /// </summary>
    private const int ActionRouteToleranceInTiles = 2;

    private readonly List<FixedVector2> _navigationPath = [];
    private readonly IReadOnlyList<FixedVector2> _readOnlyNavigationPath;
    private readonly List<FixedVector2> _routeWaypoints = [];
    private readonly IReadOnlyList<FixedVector2> _readOnlyRouteWaypoints;

    /// <summary>
    /// Gets the stable source unit-definition identifier.
    /// </summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>
    /// Gets the current eight-bit clockwise body angle, where zero is north and 64 is east.
    /// </summary>
    public byte BodyAngle
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the faction-wide weapons level captured when this unit was produced.
    /// </summary>
    public int ArmorUpgradeLevel
    {
        get; private set;
    }

    /// <summary>
    /// Gets the configuration word of a modular prototype, or zero for a regular unit.
    /// </summary>
    public int PrototypeConfigurationWord
    {
        get; private set;
    }

    /// <summary>
    /// Gets the current movement destination in world pixels.
    /// </summary>
    public FixedVector2 Destination
    {
        get; private set;
    }

    /// <summary>
    /// Gets the current velocity in world pixels per simulation tick.
    /// </summary>
    public FixedVector2 Velocity
    {
        get; private set;
    }

    /// <summary>
    /// Gets the remaining deterministic world-space navigation waypoints.
    /// </summary>
    public IReadOnlyList<FixedVector2> NavigationPath => _readOnlyNavigationPath;

    /// <summary>
    /// Gets the stops of the route the player laid out, in the order they are driven to.
    /// </summary>
    /// <remarks>
    /// This is the order, not the way: every entry is a destination of its own, and the
    /// pathfinder works out how to get to each of them. The list shrinks from the front as the
    /// unit reaches its stops and is empty for a unit that was given an ordinary move order.
    /// </remarks>
    public IReadOnlyList<FixedVector2> RouteWaypoints => _readOnlyRouteWaypoints;

    /// <summary>
    /// Gets the identifier of the route this unit belongs to, or zero without one.
    /// </summary>
    /// <remarks>
    /// Every unit of one route order carries the same identifier. The overlay draws one line
    /// per identifier instead of one per unit, so a selected group shows a single path.
    /// </remarks>
    public uint RoutePathId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the number of consecutive ticks for which movement was blocked.
    /// </summary>
    public int BlockedMovementTicks
    {
        get; private set;
    }

    /// <summary>
    /// Gets the player-local group movement identifier, or zero for individual navigation.
    /// </summary>
    public uint MovementGroupId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the unit this unit currently gives way to, or null when it yields to no one.
    /// </summary>
    /// <remarks>
    /// Two units that block each other must not both dodge: they would plan their escape
    /// from the same snapshot, pick the same side, and meet again one row further on. The
    /// unit that dodges first therefore records whom it yields to. It drives its escape route
    /// without replanning, and the unit it yields to keeps its route and waits.
    /// </remarks>
    public Guid? YieldingToEntityId
    {
        get; private set;
    }

    /// <summary>
    /// Gets how many ticks the unit may still spend leaving the building that produced it.
    /// </summary>
    /// <remarks>
    /// A finished unit starts in the doorway, on tiles the navigation map treats as blocked,
    /// and walks out on an explicitly assigned path. While it does, the movement system must
    /// not look for a new path and the conflict resolver must not send it on a detour, because
    /// neither can plan from inside a building. The counter is also the safety net: when it
    /// runs out the unit is placed on its exit cell, which is what production did before.
    /// </remarks>
    public int LeavingProducerTicks
    {
        get; private set;
    }

    /// <summary>Gets whether the unit is still walking out of its producer.</summary>
    public bool IsLeavingProducer => LeavingProducerTicks > 0;

    /// <summary>
    /// Gets the entity-targeted action to execute after movement, when present.
    /// </summary>
    public UnitActionKind? PendingActionKind
    {
        get; private set;
    }

    /// <summary>
    /// Gets the target of the pending entity action, when present.
    /// </summary>
    public Guid? TargetEntityId
    {
        get; private set;
    }

    /// <summary>
    /// Gets the point an explicitly forced attack was aimed at, when it targets no entity.
    /// </summary>
    /// <remarks>
    /// An attack order carries exactly one of the two: an entity that can move and die, or a
    /// piece of ground that stays where it is. The destination cannot hold the point instead,
    /// because the approach rewrites it while the unit closes in.
    /// </remarks>
    public FixedVector2? AttackGroundPosition
    {
        get; private set;
    }

    /// <summary>
    /// Gets the outside position from which this unit started its scripted repair entry.
    /// </summary>
    public FixedVector2? RepairEntryOrigin
    {
        get; private set;
    }

    /// <summary>Gets the container carrying this unit, when it is loaded.</summary>
    public Guid? ContainerEntityId
    {
        get; private set;
    }

    /// <summary>Gets whether this transporter has been told to put its passengers out.</summary>
    public bool IsUnloadRequested
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether an action of this unit is aiming its attached weapon mount.
    /// </summary>
    /// <remarks>
    /// The repair assembly of a modular vehicle turns its mount onto its own target. While it
    /// does, nothing else may turn the mount, or the two would fight over it every tick and the
    /// assembly would never come to bear.
    /// </remarks>
    public bool HasMountedAction => PendingActionKind == UnitActionKind.RepairUnit;

    /// <summary>Gets whether this unit is riding inside a container.</summary>
    public bool IsLoaded => ContainerEntityId is not null;

    /// <summary>Gets the elapsed direct-animation ticks of an armed suicide attack, or minus one.</summary>
    public int SuicidePreparationElapsedTicks { get; private set; } = -1;

    /// <summary>Gets the suicide weapon waiting for its preparation animation, or minus one.</summary>
    public int SuicideWeaponId { get; private set; } = -1;

    /// <summary>Gets the stored impact point of an armed suicide attack.</summary>
    public FixedVector2? SuicideTargetPosition
    {
        get; private set;
    }

    /// <summary>Gets whether the unit is currently committed to a suicide attack.</summary>
    public bool IsPreparingSuicide => SuicidePreparationElapsedTicks >= 0;

    /// <summary>
    /// Initializes the common runtime state of a mobile entity.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    protected MobileEntity(
        FixedVector2 position,
        int maximumHitPoints,
        int ownerId,
        int definitionId,
        int spriteId)
        : base(position, maximumHitPoints, ownerId, spriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        DefinitionId = definitionId;
        Destination = position;
        _readOnlyNavigationPath = _navigationPath.AsReadOnly();
        _readOnlyRouteWaypoints = _routeWaypoints.AsReadOnly();
    }

    /// <summary>
    /// Assigns a new movement destination and invalidates the previous route.
    /// </summary>
    /// <param name="destination">The requested deterministic world destination.</param>
    internal void AssignDestination(FixedVector2 destination)
    {
        ClearPendingAction();
        SetDestination(destination);
    }

    /// <summary>
    /// Assigns one formation destination belonging to a shared group movement order.
    /// </summary>
    /// <param name="destination">The unit's exact formation destination.</param>
    /// <param name="movementGroupId">The positive player-local movement group identifier.</param>
    internal void AssignGroupDestination(FixedVector2 destination, uint movementGroupId)
    {
        if (movementGroupId == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(movementGroupId));
        }

        ClearPendingAction();
        SetDestination(destination);
        MovementGroupId = movementGroupId;
    }

    /// <summary>
    /// Assigns an entity-targeted action and its required movement destination.
    /// </summary>
    /// <param name="kind">The action to execute after reaching the destination.</param>
    /// <param name="targetEntityId">The non-empty target entity identifier.</param>
    /// <param name="destination">The target's deterministic world position.</param>
    internal void AssignAction(
        UnitActionKind kind,
        Guid targetEntityId,
        FixedVector2 destination)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (targetEntityId == Guid.Empty)
        {
            throw new ArgumentException("The target identifier must not be empty.", nameof(targetEntityId));
        }

        RepairEntryOrigin = null;
        PendingActionKind = kind;
        TargetEntityId = targetEntityId;
        AttackGroundPosition = null;
        ClearRoute();
        SetDestination(destination);
    }

    /// <summary>
    /// Orders an explicitly forced attack on one point of the map.
    /// </summary>
    /// <param name="position">The point to fire at.</param>
    internal void AssignGroundAttack(FixedVector2 position)
    {
        RepairEntryOrigin = null;
        PendingActionKind = UnitActionKind.Attack;
        TargetEntityId = null;
        AttackGroundPosition = position;
        SetDestination(position);
    }

    /// <summary>
    /// Cancels the current entity-targeted action without changing movement.
    /// </summary>
    internal void ClearPendingAction()
    {
        if (PendingActionKind == UnitActionKind.RepairUnit)
        {
            FiringTicks = 0;
        }

        RepairEntryOrigin = null;
        PendingActionKind = null;
        TargetEntityId = null;
        AttackGroundPosition = null;
    }

    /// <summary>
    /// Starts the final scripted step from a reachable approach position into a repair target.
    /// </summary>
    /// <param name="entryPosition">The point inside the target building.</param>
    internal void BeginBuildingRepairEntry(FixedVector2 entryPosition)
    {
        if (PendingActionKind != UnitActionKind.RepairBuilding || TargetEntityId is null)
        {
            throw new InvalidOperationException("Only a pending building repair can enter its target.");
        }

        RepairEntryOrigin = Position;
        SetDestination(entryPosition);
        SetNavigationPath([entryPosition]);
    }

    /// <summary>
    /// Cancels a repair entry and returns a partly entered unit to its reachable approach point.
    /// </summary>
    internal void CancelBuildingRepairEntry()
    {
        FixedVector2? origin = RepairEntryOrigin;
        ClearPendingAction();
        if (origin is FixedVector2 approachPosition)
        {
            PlaceAt(approachPosition);
        }
        else
        {
            CompleteMovement();
        }
    }

    /// <summary>
    /// Updates the destination of the current entity-targeted action.
    /// </summary>
    /// <param name="destination">The current deterministic action destination.</param>
    /// <remarks>
    /// An attacker that chases a moving target receives the target's position on every tick. Searching its route again
    /// for every such step took most of the simulation time of a large fight: 17,507 searches in 2000 ticks on MLTI_02.
    /// While the unit still has a route and the new destination lies within <see cref="ActionRouteToleranceInTiles"/>
    /// of the old one, the unit therefore keeps the route and follows it to its end, at most twelve waypoints, where
    /// the route to the new destination is searched.
    /// </remarks>
    internal void UpdateActionDestination(FixedVector2 destination)
    {
        if (PendingActionKind is null)
        {
            throw new InvalidOperationException("The unit has no pending action to update.");
        }

        if (Destination == destination)
        {
            return;
        }

        Point currentCell = UnitNavigationGrid.GetCell(Destination);
        Point nextCell = UnitNavigationGrid.GetCell(destination);
        int movedTiles = Math.Max(Math.Abs(currentCell.X - nextCell.X), Math.Abs(currentCell.Y - nextCell.Y));
        if (_navigationPath.Count > 0 && movedTiles <= ActionRouteToleranceInTiles)
        {
            Destination = destination;
            return;
        }

        SetDestination(destination);
    }

    /// <summary>
    /// Stops at the current position while retaining the pending entity action.
    /// </summary>
    internal void HoldPositionForAction() => CompleteMovement();

    /// <summary>Ends an invalid attack and sends airborne bombers back even if their racks are still full.</summary>
    internal void EndAttack()
    {
        if (this is Aircraft { IsAirborne: true, Sortie: { } sortie } bomber)
        {
            sortie.ReturnHome(bomber);
            return;
        }

        CancelActionAndMovement();
    }

    /// <summary>
    /// Cancels the pending entity action and its remaining movement route.
    /// </summary>
    internal void CancelActionAndMovement()
    {
        ClearPendingAction();
        CompleteMovement();
    }

    /// <summary>Records that this transporter should empty itself once it can.</summary>
    internal void RequestUnload() => IsUnloadRequested = true;

    /// <summary>Drops a pending unload request.</summary>
    internal void ClearUnloadRequest() => IsUnloadRequested = false;

    /// <summary>Assigns or clears the transport carrying this unit.</summary>
    /// <param name="containerEntityId">The non-empty container identifier, or null.</param>
    internal void SetContainerEntityId(Guid? containerEntityId)
    {
        if (containerEntityId == Guid.Empty || containerEntityId == Id)
        {
            throw new ArgumentException("A unit needs a different non-empty container identifier.", nameof(containerEntityId));
        }

        ContainerEntityId = containerEntityId;
    }

    /// <summary>Starts the direct animation that precedes a suicide detonation.</summary>
    /// <param name="weaponId">The self-destruct weapon identifier.</param>
    /// <param name="targetPosition">The impact point retained during the preparation.</param>
    /// <param name="rawAnimationSelector">The direct MOBD sequence selector.</param>
    internal void BeginSuicidePreparation(
        int weaponId,
        FixedVector2 targetPosition,
        int rawAnimationSelector)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(weaponId);
        ArgumentOutOfRangeException.ThrowIfNegative(rawAnimationSelector);
        if (IsDestroyed || IsPreparingSuicide)
        {
            throw new InvalidOperationException("Only a living idle suicide unit can begin preparation.");
        }

        CancelActionAndMovement();
        BodyAngle = SuicidePreparationBodyAngle;
        RawAnimationSelector = rawAnimationSelector;
        AnimationIndex = 0;
        DirectionTableIndex = -1;
        FrameIndex = 0;
        SuicidePreparationElapsedTicks = 0;
        SuicideWeaponId = weaponId;
        SuicideTargetPosition = targetPosition;
    }

    /// <summary>Advances an active suicide preparation by one simulation tick.</summary>
    internal void AdvanceSuicidePreparation()
    {
        if (!IsPreparingSuicide)
        {
            throw new InvalidOperationException("The unit is not preparing a suicide attack.");
        }

        SuicidePreparationElapsedTicks++;
    }

    /// <summary>Clears an active suicide preparation and its direct animation selector.</summary>
    internal void CancelSuicidePreparation()
    {
        SuicidePreparationElapsedTicks = -1;
        SuicideWeaponId = -1;
        SuicideTargetPosition = null;
        RawAnimationSelector = -1;
    }

    /// <summary>Restores container, unload, and suicide-preparation state from a snapshot.</summary>
    /// <param name="containerEntityId">The optional carrying entity.</param>
    /// <param name="isUnloadRequested">Whether an unload request was pending.</param>
    /// <param name="suicideElapsedTicks">Minus one, or the elapsed preparation ticks.</param>
    /// <param name="suicideWeaponId">Minus one, or the self-destruct weapon identifier.</param>
    /// <param name="suicideTargetPosition">The stored impact point while active.</param>
    internal void RestoreTransportAndSuicideState(
        Guid? containerEntityId,
        bool isUnloadRequested,
        int suicideElapsedTicks,
        int suicideWeaponId,
        FixedVector2? suicideTargetPosition)
    {
        SetContainerEntityId(containerEntityId);
        IsUnloadRequested = isUnloadRequested;
        ArgumentOutOfRangeException.ThrowIfLessThan(suicideElapsedTicks, -1);
        ArgumentOutOfRangeException.ThrowIfLessThan(suicideWeaponId, -1);
        if ((suicideElapsedTicks >= 0) != (suicideWeaponId >= 0) ||
            (suicideElapsedTicks >= 0) != suicideTargetPosition.HasValue)
        {
            throw new ArgumentException(
                "The persisted suicide preparation is incomplete.",
                nameof(suicideElapsedTicks));
        }

        SuicidePreparationElapsedTicks = suicideElapsedTicks;
        SuicideWeaponId = suicideWeaponId;
        SuicideTargetPosition = suicideTargetPosition;
    }

    /// <summary>
    /// Replaces the remaining route without changing the requested destination.
    /// </summary>
    /// <param name="waypoints">The ordered deterministic world waypoints.</param>
    internal void SetNavigationPath(IEnumerable<FixedVector2> waypoints)
    {
        ArgumentNullException.ThrowIfNull(waypoints);
        _navigationPath.Clear();
        _navigationPath.AddRange(waypoints);
    }

    /// <summary>Adds one stop to the end of the route this unit drives.</summary>
    /// <param name="waypoint">The deterministic world position of the new stop.</param>
    /// <param name="pathId">The non-zero identifier shared by the route's units.</param>
    internal void AppendRouteWaypoint(FixedVector2 waypoint, uint pathId)
    {
        ArgumentOutOfRangeException.ThrowIfZero(pathId);
        _routeWaypoints.Add(waypoint);
        RoutePathId = pathId;
    }

    /// <summary>Drops the stop at the head of the route, which has been reached.</summary>
    /// <remarks>
    /// The stop a unit is driving to stays in the route until it stands on it, because the
    /// route is also what the overlay draws: a stop that left the list the moment it was handed
    /// to the movement system would never be drawn.
    /// </remarks>
    internal void RemoveReachedRouteWaypoint()
    {
        if (_routeWaypoints.Count == 0)
        {
            return;
        }

        _routeWaypoints.RemoveAt(0);
        if (_routeWaypoints.Count == 0)
        {
            RoutePathId = 0;
        }
    }

    /// <summary>Drops the whole remaining route.</summary>
    internal void ClearRoute()
    {
        _routeWaypoints.Clear();
        RoutePathId = 0;
    }

    /// <summary>Restores a persisted route without driving any of it.</summary>
    /// <param name="waypoints">The remaining stops in driving order.</param>
    /// <param name="pathId">The route identifier, zero when there are no stops left.</param>
    internal void RestoreRoute(IEnumerable<FixedVector2> waypoints, uint pathId)
    {
        ArgumentNullException.ThrowIfNull(waypoints);
        _routeWaypoints.Clear();
        _routeWaypoints.AddRange(waypoints);
        if ((_routeWaypoints.Count == 0) != (pathId == 0))
        {
            throw new ArgumentException(
                "A route identifier and its remaining stops must both be present or both absent.",
                nameof(pathId));
        }

        RoutePathId = pathId;
    }

    /// <summary>
    /// Starts the walk out of the building that produced this unit.
    /// </summary>
    /// <param name="exitPosition">The first free position outside the producer's footprint.</param>
    /// <param name="timeoutTicks">The positive number of ticks the walk may take.</param>
    internal void BeginLeavingProducer(FixedVector2 exitPosition, int timeoutTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeoutTicks);
        SetDestination(exitPosition);
        SetNavigationPath([exitPosition]);
        LeavingProducerTicks = timeoutTicks;
    }

    /// <summary>
    /// Counts down the walk out of the producer and reports whether it is still running.
    /// </summary>
    /// <returns>Whether the unit is still leaving after this tick.</returns>
    internal bool AdvanceLeavingProducer()
    {
        if (LeavingProducerTicks > 0)
        {
            LeavingProducerTicks--;
        }

        return IsLeavingProducer;
    }

    /// <summary>Ends the walk out of the producer.</summary>
    internal void CompleteLeavingProducer() => LeavingProducerTicks = 0;

    /// <summary>
    /// Sends the unit to the gathering point of the building that produced it.
    /// </summary>
    /// <param name="rallyPoint">The gathering point.</param>
    /// <param name="afterLeavingProducer">
    /// Whether the unit still has to walk out of the doorway first. In that case the exit
    /// remains the current destination and the gathering point is remembered as the order to
    /// follow once the doorway is clear. A later order can replace this waiting destination.
    /// </param>
    internal void AssignRallyPointDestination(FixedVector2 rallyPoint, bool afterLeavingProducer)
    {
        if (!afterLeavingProducer)
        {
            AssignDestination(rallyPoint);
            return;
        }

        RallyPointDestination = rallyPoint;
    }

    /// <summary>
    /// Gets the destination to head for once the walk out of the producer is done.
    /// </summary>
    public FixedVector2? RallyPointDestination
    {
        get; private set;
    }

    /// <summary>Continues to the latest ordered destination after leaving the producer.</summary>
    internal void ContinueAfterLeavingProducer()
    {
        FixedVector2? destination = RallyPointDestination;
        RallyPointDestination = null;
        if (destination is FixedVector2 next)
        {
            uint movementGroupId = MovementGroupId;
            SetDestination(next);
            MovementGroupId = movementGroupId;
        }
    }

    /// <summary>
    /// Restores the destination queued until the producer exit is complete.
    /// </summary>
    /// <param name="rallyPointDestination">The queued destination, or null.</param>
    internal void RestoreRallyPointDestination(FixedVector2? rallyPointDestination) =>
        RallyPointDestination = rallyPointDestination;

    /// <summary>
    /// Places the unit on one position without a movement step.
    /// </summary>
    /// <param name="position">The world position to occupy.</param>
    /// <remarks>
    /// This is the safety net of the walk out of a producer: a unit whose doorway stayed
    /// blocked ends up on its exit position instead of standing inside the building forever.
    /// </remarks>
    internal void PlaceAt(FixedVector2 position)
    {
        Position = position;
        Velocity = FixedVector2.Zero;
        LeavingProducerTicks = 0;
        _navigationPath.Clear();
        BlockedMovementTicks = 0;
        YieldingToEntityId = null;
    }

    /// <summary>
    /// Restores the remaining exit time read from a persisted level.
    /// </summary>
    /// <param name="leavingProducerTicks">The non-negative remaining exit time.</param>
    internal void RestoreLeavingProducerState(int leavingProducerTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(leavingProducerTicks);
        LeavingProducerTicks = leavingProducerTicks;
    }

    /// <summary>
    /// Accepts the nearest reachable navigation destination without changing a pending action.
    /// </summary>
    /// <param name="destination">The reachable deterministic world destination.</param>
    internal void AcceptNavigationDestination(FixedVector2 destination) => Destination = destination;

    /// <summary>
    /// Replaces the waypoint the unit currently steers to.
    /// </summary>
    /// <remarks>
    /// A unit that shares tiles refines the calculated tile anchor into the sub-cell it
    /// claims in that tile. Storing the refined waypoint keeps the claim stable across
    /// ticks, so the unit approaches its sub-cell instead of snapping into it on arrival.
    /// </remarks>
    /// <param name="position">The refined deterministic world waypoint.</param>
    internal void ReplaceNextNavigationWaypoint(FixedVector2 position)
    {
        if (_navigationPath.Count == 0)
        {
            throw new InvalidOperationException("The unit has no navigation waypoint to replace.");
        }

        _navigationPath[0] = position;
    }

    /// <summary>
    /// Removes the waypoint reached by the unit.
    /// </summary>
    internal void CompleteNavigationWaypoint()
    {
        if (_navigationPath.Count == 0)
        {
            throw new InvalidOperationException("The unit has no navigation waypoint to complete.");
        }

        _navigationPath.RemoveAt(0);
    }

    /// <summary>
    /// Applies one accepted deterministic movement step.
    /// </summary>
    /// <param name="position">The new world position.</param>
    /// <param name="velocity">The movement delta applied during the tick.</param>
    /// <param name="bodyAngle">The body angle reached during the tick.</param>
    internal void ApplyMovement(FixedVector2 position, FixedVector2 velocity, byte bodyAngle)
    {
        SetBodyAngle(bodyAngle);
        Position = position;
        Velocity = velocity;
        BlockedMovementTicks = 0;
    }

    /// <summary>Center of the navigation footprint for rendering and weapon origins.</summary>
    public FixedVector2 GetGroundAnchor()
    {
        FixedVector2 anchor = Position;
        if (UnitDefinitionCatalog.TryGet(DefinitionId, out UnitDefinition? definition) &&
            definition.NavigationSizeInTiles % 2 != 0)
        {
            Fixed64 halfTile = Fixed64.FromInt32(MapTile.WidthInPixels / 2);
            anchor = new FixedVector2(anchor.X + halfTile, anchor.Y + halfTile);
        }

        return anchor;
    }

    /// <summary>
    /// Applies one in-place rotation step, which is a movement without translation.
    /// </summary>
    /// <param name="bodyAngle">The body angle reached during the tick.</param>
    internal void ApplyRotation(byte bodyAngle)
    {
        SetBodyAngle(bodyAngle);
        Velocity = FixedVector2.Zero;
        BlockedMovementTicks = 0;
    }

    /// <summary>
    /// Turns the body towards what the unit is shooting at.
    /// </summary>
    /// <param name="bodyAngle">The body angle reached during the tick.</param>
    internal void TurnTowardsTarget(byte bodyAngle) => SetBodyAngle(bodyAngle);

    /// <summary>
    /// Stores one body angle together with its rounded eight-way direction.
    /// </summary>
    /// <param name="bodyAngle">The clockwise angle where zero is north.</param>
    private void SetBodyAngle(byte bodyAngle)
    {
        BodyAngle = bodyAngle;
        Direction = KkndDirectionAngle.ToEightDirection(bodyAngle);
    }

    /// <summary>
    /// Records a blocked movement tick and clears velocity.
    /// </summary>
    internal void RegisterBlockedMovement()
    {
        Velocity = FixedVector2.Zero;
        BlockedMovementTicks = checked(BlockedMovementTicks + 1);
    }

    /// <summary>
    /// Stops visual movement without recording a navigation blockage.
    /// </summary>
    internal void StopMovement() => Velocity = FixedVector2.Zero;

    /// <summary>
    /// Completes a route at the reachable position selected by navigation.
    /// </summary>
    internal void CompleteMovement()
    {
        Destination = Position;
        Velocity = FixedVector2.Zero;
        _navigationPath.Clear();
        BlockedMovementTicks = 0;
        MovementGroupId = 0;
        YieldingToEntityId = null;
    }

    /// <summary>
    /// Records that this unit drives an escape route to give way to another unit.
    /// </summary>
    /// <param name="rightOfWayEntityId">The non-empty identifier of the unit keeping its route.</param>
    internal void BeginYielding(Guid rightOfWayEntityId)
    {
        if (rightOfWayEntityId == Guid.Empty || rightOfWayEntityId == Id)
        {
            throw new ArgumentException(
                "A unit must yield to another existing unit.",
                nameof(rightOfWayEntityId));
        }

        YieldingToEntityId = rightOfWayEntityId;
    }

    /// <summary>
    /// Ends giving way, so the unit is routed normally again.
    /// </summary>
    internal void EndYielding() => YieldingToEntityId = null;

    /// <summary>
    /// Restores the unit this unit gives way to from a persisted entity.
    /// </summary>
    /// <param name="rightOfWayEntityId">The unit keeping its route, or null.</param>
    internal void RestoreYielding(Guid? rightOfWayEntityId)
    {
        if (rightOfWayEntityId is Guid entityId)
        {
            BeginYielding(entityId);
        }
        else
        {
            EndYielding();
        }
    }

    /// <summary>
    /// Restores complete deterministic movement state from a persisted entity.
    /// </summary>
    /// <param name="destination">The requested destination.</param>
    /// <param name="velocity">The current velocity.</param>
    /// <param name="navigationPath">The remaining route.</param>
    /// <param name="blockedMovementTicks">The consecutive blocked tick count.</param>
    internal void RestoreMovementState(
        FixedVector2 destination,
        FixedVector2 velocity,
        IEnumerable<FixedVector2> navigationPath,
        int blockedMovementTicks)
    {
        ArgumentNullException.ThrowIfNull(navigationPath);
        ArgumentOutOfRangeException.ThrowIfNegative(blockedMovementTicks);
        Destination = destination;
        Velocity = velocity;
        _navigationPath.Clear();
        _navigationPath.AddRange(navigationPath);
        BlockedMovementTicks = blockedMovementTicks;
    }

    /// <summary>
    /// Restores the player-local movement group identifier from a gameplay snapshot.
    /// </summary>
    /// <param name="movementGroupId">The restored identifier, or zero for no group.</param>
    internal void RestoreMovementGroup(uint movementGroupId) => MovementGroupId = movementGroupId;

    /// <summary>
    /// Restores the optional entity-targeted action from persisted state.
    /// </summary>
    /// <param name="kind">The pending action, when present.</param>
    /// <param name="targetEntityId">The corresponding target, when present.</param>
    internal void RestorePendingAction(
        UnitActionKind? kind,
        Guid? targetEntityId,
        FixedVector2? attackGroundPosition = null)
    {
        // An action targets an entity or, for a forced attack, a point; never both and never
        // neither, and an action-less unit carries no target at all.
        bool hasTarget = targetEntityId.HasValue ^ attackGroundPosition.HasValue;
        if (kind.HasValue != hasTarget ||
            (kind is UnitActionKind actionKind && !Enum.IsDefined(actionKind)) ||
            targetEntityId == Guid.Empty ||
            (attackGroundPosition.HasValue && kind != UnitActionKind.Attack))
        {
            throw new ArgumentException("The persisted mobile action is invalid.");
        }

        PendingActionKind = kind;
        TargetEntityId = targetEntityId;
        AttackGroundPosition = attackGroundPosition;
    }

    /// <summary>
    /// Restores the optional origin of a scripted repair entry.
    /// </summary>
    /// <param name="origin">The persisted outside approach position.</param>
    internal void RestoreRepairEntryOrigin(FixedVector2? origin)
    {
        if (origin.HasValue && PendingActionKind != UnitActionKind.RepairBuilding)
        {
            throw new ArgumentException(
                "Only a pending building repair may contain an entry origin.",
                nameof(origin));
        }

        RepairEntryOrigin = origin;
    }

    /// <summary>
    /// Changes the movement destination without modifying a pending action.
    /// Orders received during the producer exit wait until the exit path is complete.
    /// </summary>
    /// <param name="destination">The requested deterministic world destination.</param>
    private void SetDestination(FixedVector2 destination)
    {
        if (IsLeavingProducer)
        {
            RallyPointDestination = destination;
            return;
        }

        Destination = destination;
        _navigationPath.Clear();
        BlockedMovementTicks = 0;
        MovementGroupId = 0;
        YieldingToEntityId = null;
    }

    /// <summary>
    /// Restores production-specific unit state.
    /// </summary>
    /// <param name="armorUpgradeLevel">The captured weapons upgrade level.</param>
    /// <param name="prototypeConfigurationWord">
    /// The configuration word of a modular prototype, or zero for a regular unit.
    /// </param>
    internal void RestoreProductionState(int armorUpgradeLevel, int prototypeConfigurationWord = 0)
    {
        if ((uint)armorUpgradeLevel > GameCoreLib.Production.UpgradeEffectResolver.MaximumUpgradeLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(armorUpgradeLevel));
        }

        if (prototypeConfigurationWord != 0 &&
            ((uint)prototypeConfigurationWord > ushort.MaxValue ||
                !GameCoreLib.Production.Prototypes.PrototypeConfiguration.TryFromConfigurationWord(
                    (ushort)prototypeConfigurationWord,
                    out _)))
        {
            throw new ArgumentOutOfRangeException(nameof(prototypeConfigurationWord));
        }

        ArmorUpgradeLevel = armorUpgradeLevel;
        PrototypeConfigurationWord = prototypeConfigurationWord;
    }
}
