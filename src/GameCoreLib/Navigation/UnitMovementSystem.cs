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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Advances mobile entities with deterministic fixed-point movement and cell reservations.
/// </summary>
/// <remarks>
/// Body rotation is a movement: a ground unit that does not face its route turns in place
/// for as many ticks as its speed-dependent rotation requires before it translates, while
/// an aircraft cannot rotate on the ground and therefore turns by flying a curve.
/// </remarks>
internal sealed class UnitMovementSystem
{
    private const int RepathIntervalInBlockedTicks = 10;
    private const int GroupRepathIntervalInBlockedTicks = 20;
    private const int MaximumNavigationLookAhead = 12;

    private readonly GameMap _map;
    private readonly FlowFieldRepository? _flowFields;
    private readonly MultiplayerMatchState? _match;

    /// <summary>
    /// Creates a movement system for one gameplay map.
    /// </summary>
    /// <param name="map">The map whose mobile entities are advanced.</param>
    /// <param name="flowFields">The optional shared group-flow-field repository.</param>
    /// <param name="match">The optional current team relationships.</param>
    internal UnitMovementSystem(
        GameMap map,
        FlowFieldRepository? flowFields = null,
        MultiplayerMatchState? match = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
        _flowFields = flowFields;
        _match = match;
    }

    /// <summary>
    /// Calculates movement intentions from one state and resolves them in a stable order.
    /// </summary>
    internal void AdvanceTick()
    {
        MobileEntity[] units = _map.Entities
            .OfType<MobileEntity>()
            .Where(unit => unit.HitPoints > 0 &&
                !unit.IsLoaded &&
                !unit.IsPreparingSuicide &&
                UnitDefinitionCatalog.TryGet(unit.DefinitionId, out _))
            .OrderByDescending(unit => unit.BlockedMovementTicks)
            .ThenBy(unit => unit.Id)
            .ToArray();
        if (units.Length == 0)
        {
            return;
        }

        var navigationMap = new UnitNavigationMap(_map, _match);
        IUnitPathfinder pathfinder = UnitPathfinderFactory.Create(navigationMap);
        var pathCache = new UnitNavigationPathCache();
        FlowFieldGroupCatalog? flowFieldGroups = _flowFields is null
            ? null
            : FlowFieldGroupCatalog.Create(_map, units);
        if (flowFieldGroups is not null)
        {
            _flowFields!.Retain(flowFieldGroups.ActiveKeys);
        }

        foreach (MobileEntity unit in units)
        {
            AdvanceProducerExit(unit);
        }

        UnitRightOfWay rightOfWay = UnitRightOfWay.Create(units);
        Dictionary<Point, int> subCellClaims = CreateSubCellClaims(units);
        UnitMovementIntention?[] intentions = units
            .Select(unit => CreateIntention(
                unit,
                UnitDefinitionCatalog.Get(unit.DefinitionId),
                pathfinder,
                navigationMap,
                pathCache,
                units,
                _flowFields,
                flowFieldGroups,
                subCellClaims,
                rightOfWay))
            .ToArray();
        new UnitMovementConflictResolver(navigationMap).Resolve(units, intentions);
    }

    /// <summary>
    /// Advances the walk of one unit out of the building that produced it.
    /// </summary>
    /// <param name="unit">The unit to advance.</param>
    /// <remarks>
    /// The walk ends as soon as the unit stands on its exit position. If it runs out of time
    /// instead — the doorway stayed blocked for the whole span — the unit is placed on that
    /// position, which is where production put it before it walked at all.
    /// </remarks>
    private static void AdvanceProducerExit(MobileEntity unit)
    {
        if (!unit.IsLeavingProducer)
        {
            return;
        }

        if (unit.Position == unit.Destination)
        {
            unit.CompleteLeavingProducer();
            unit.ContinueAfterLeavingProducer();
            return;
        }

        if (!unit.AdvanceLeavingProducer())
        {
            unit.PlaceAt(unit.Destination);
            unit.ContinueAfterLeavingProducer();
        }
    }

    /// <summary>
    /// Creates one unit's proposed movement from the unchanged positions of the current tick.
    /// </summary>
    private static UnitMovementIntention? CreateIntention(
        MobileEntity unit,
        UnitDefinition definition,
        IUnitPathfinder pathfinder,
        UnitNavigationMap navigationMap,
        UnitNavigationPathCache pathCache,
        IReadOnlyList<MobileEntity> units,
        FlowFieldRepository? flowFields,
        FlowFieldGroupCatalog? flowFieldGroups,
        Dictionary<Point, int> subCellClaims,
        UnitRightOfWay rightOfWay)
    {
        if (unit.IsDormant)
        {
            return null;
        }

        if (unit is Aircraft { FlightState: not AircraftFlightState.Flying })
        {
            // Taking off, descending, and parked aircraft are advanced vertically only.
            unit.StopMovement();
            return null;
        }

        if (unit.Position == unit.Destination)
        {
            unit.CompleteMovement();
            return null;
        }

        if (unit is Aircraft)
        {
            FixedVector2 destination = navigationMap.ClampFlight(unit.Destination);
            if (destination != unit.Destination)
            {
                unit.AcceptNavigationDestination(destination);
            }

            AssignStraightLineFlight(unit);
        }
        else
        {
            AssignNavigationPath(
                unit,
                definition,
                pathfinder,
                navigationMap,
                pathCache,
                units,
                flowFields,
                flowFieldGroups,
                rightOfWay);
        }

        if (unit.NavigationPath.Count == 0 &&
            UnitNavigationGrid.GetCell(unit.Position) ==
                UnitNavigationGrid.GetCell(unit.Destination))
        {
            // The last step of a route can end inside the unit's own tile. Paths are planned
            // between tile anchors, so the grid has nothing left to plan there and would report
            // the unit as blocked forever, while everything that waits for it to stand exactly
            // on its destination waits with it. The remaining pixels are covered directly.
            unit.SetNavigationPath([unit.Destination]);
        }

        if (unit.NavigationPath.Count == 0)
        {
            unit.RegisterBlockedMovement();
            return null;
        }

        if (definition.FootprintKind == UnitFootprintKind.SubCell &&
            !UnitSubCell.IsAligned(unit.NavigationPath[0]) &&
            !TryClaimNextSubCell(unit, subCellClaims))
        {
            unit.RegisterBlockedMovement();
            return null;
        }

        FixedVector2 waypoint = unit.NavigationPath[0];
        long dx = checked(waypoint.X.RawValue - unit.Position.X.RawValue);
        long dy = checked(waypoint.Y.RawValue - unit.Position.Y.RawValue);
        long step = UnitMovementTiming.GetStepPerTick(GetMovementSpeed(unit, definition));
        UInt128 distanceSquared = GetSquaredLength(dx, dy);
        UInt128 stepSquared = (UInt128)step * (UInt128)step;
        bool isScriptedBacking = unit is Vehicle
        {
            TankerState: TankerState.BackingIntoOilExtractor or
                TankerState.BackingIntoPowerStation,
        };
        // Keep the approach heading fixed during the final docking movement.
        byte desiredAngle = isScriptedBacking
            ? unit.BodyAngle
            : KkndDirectionAngle.FromVector(dx, dy, unit.BodyAngle);
        byte bodyAngle = isScriptedBacking
            ? unit.BodyAngle
            : UnitTurning.StepToward(
                unit.BodyAngle,
                desiredAngle,
                UnitTurning.GetAnglePerTick(definition));
        if (definition.Kind == ProductionProductKind.Aircraft)
        {
            UnitMovementIntention flight = CreateAircraftIntention(
                unit,
                waypoint,
                dx,
                dy,
                step,
                distanceSquared,
                stepSquared,
                bodyAngle);
            FixedVector2 position = navigationMap.ClampFlight(flight.Position);
            return flight with
            {
                Position = position,
                Velocity = FixedVector2.FromRaw(
                    position.X.RawValue - unit.Position.X.RawValue,
                    position.Y.RawValue - unit.Position.Y.RawValue),
            };
        }

        if (Math.Abs(UnitTurning.GetSignedDifference(bodyAngle, desiredAngle)) >
            UnitTurning.MaximumMovementDeviation)
        {
            return new UnitMovementIntention(
                unit.Position,
                FixedVector2.Zero,
                ReachesWaypoint: false,
                bodyAngle,
                IsRotationOnly: true);
        }

        return CreateDirectIntention(
            unit,
            waypoint,
            dx,
            dy,
            step,
            distanceSquared,
            stepSquared,
            bodyAngle);
    }

    /// <summary>
    /// Creates one proposed step that moves straight toward the current waypoint.
    /// </summary>
    /// <param name="unit">The moving unit.</param>
    /// <param name="waypoint">The waypoint approached during this tick.</param>
    /// <param name="dx">The horizontal fixed-point distance to the waypoint.</param>
    /// <param name="dy">The vertical fixed-point distance to the waypoint.</param>
    /// <param name="step">The fixed-point distance covered in one tick.</param>
    /// <param name="distanceSquared">The squared distance to the waypoint.</param>
    /// <param name="stepSquared">The squared tick distance.</param>
    /// <param name="bodyAngle">The body angle reached during this tick.</param>
    /// <returns>The proposed movement.</returns>
    private static UnitMovementIntention CreateDirectIntention(
        MobileEntity unit,
        FixedVector2 waypoint,
        long dx,
        long dy,
        long step,
        UInt128 distanceSquared,
        UInt128 stepSquared,
        byte bodyAngle)
    {
        if (distanceSquared <= stepSquared)
        {
            return new UnitMovementIntention(
                waypoint,
                FixedVector2.FromRaw(dx, dy),
                ReachesWaypoint: true,
                bodyAngle,
                IsRotationOnly: false);
        }

        ulong distance = IntegerSquareRoot(distanceSquared);
        if (distance == 0)
        {
            throw new InvalidOperationException("A non-zero movement vector has zero length.");
        }

        long velocityX = checked((long)((Int128)dx * step / distance));
        long velocityY = checked((long)((Int128)dy * step / distance));
        if (velocityX == 0 && velocityY == 0)
        {
            velocityX = Math.Sign(dx);
            velocityY = Math.Sign(dy);
        }

        return new UnitMovementIntention(
            FixedVector2.FromRaw(
                checked(unit.Position.X.RawValue + velocityX),
                checked(unit.Position.Y.RawValue + velocityY)),
            FixedVector2.FromRaw(velocityX, velocityY),
            ReachesWaypoint: false,
            bodyAngle,
            IsRotationOnly: false);
    }

    /// <summary>
    /// Creates one proposed aircraft step, which always follows the current body angle.
    /// </summary>
    /// <remarks>
    /// An aircraft cannot rotate on the ground and never stops to turn, so it keeps flying
    /// at full speed while its body rotates. A target behind the aircraft therefore results
    /// in a curve or a complete loop. Only the final waypoint is approached in a straight
    /// line so the aircraft arrives exactly instead of orbiting its destination forever.
    /// </remarks>
    /// <param name="unit">The flying unit.</param>
    /// <param name="waypoint">The waypoint approached during this tick.</param>
    /// <param name="dx">The horizontal fixed-point distance to the waypoint.</param>
    /// <param name="dy">The vertical fixed-point distance to the waypoint.</param>
    /// <param name="step">The fixed-point distance covered in one tick.</param>
    /// <param name="distanceSquared">The squared distance to the waypoint.</param>
    /// <param name="stepSquared">The squared tick distance.</param>
    /// <param name="bodyAngle">The body angle reached during this tick.</param>
    /// <returns>The proposed movement.</returns>
    private static UnitMovementIntention CreateAircraftIntention(
        MobileEntity unit,
        FixedVector2 waypoint,
        long dx,
        long dy,
        long step,
        UInt128 distanceSquared,
        UInt128 stepSquared,
        byte bodyAngle)
    {
        long captureRaw = checked(
            UnitTurning.AircraftWaypointCaptureInPixels * Fixed64.OneRaw);
        UInt128 captureSquared = (UInt128)captureRaw * (UInt128)captureRaw;
        bool reachesWaypoint = distanceSquared <= captureSquared;
        if (reachesWaypoint && unit.NavigationPath.Count == 1)
        {
            return CreateDirectIntention(
                unit,
                waypoint,
                dx,
                dy,
                step,
                distanceSquared,
                stepSquared,
                bodyAngle);
        }

        (long velocityX, long velocityY) = KkndDirectionAngle.ScaleToStep(bodyAngle, step);
        return new UnitMovementIntention(
            FixedVector2.FromRaw(
                checked(unit.Position.X.RawValue + velocityX),
                checked(unit.Position.Y.RawValue + velocityY)),
            FixedVector2.FromRaw(velocityX, velocityY),
            reachesWaypoint,
            bodyAngle,
            IsRotationOnly: false);
    }

    /// <summary>
    /// Computes the squared length of a deterministic fixed-point vector.
    /// </summary>
    /// <param name="x">The horizontal component.</param>
    /// <param name="y">The vertical component.</param>
    /// <returns>The squared length.</returns>
    private static UInt128 GetSquaredLength(long x, long y)
    {
        UInt128 xMagnitude = x < 0 ? (UInt128)(-(Int128)x) : (UInt128)x;
        UInt128 yMagnitude = y < 0 ? (UInt128)(-(Int128)y) : (UInt128)y;
        return xMagnitude * xMagnitude + yMagnitude * yMagnitude;
    }

    /// <summary>
    /// Steers one airborne aircraft straight at its destination.
    /// </summary>
    /// <param name="unit">The airborne aircraft to steer.</param>
    private static void AssignStraightLineFlight(MobileEntity unit)
    {
        if (unit.NavigationPath.Count != 1 || unit.NavigationPath[0] != unit.Destination)
        {
            unit.SetNavigationPath([unit.Destination]);
        }
    }

    /// <summary>
    /// Searches and stores the route of one ground unit when its current route is stale.
    /// </summary>
    /// <param name="unit">The unit to route.</param>
    /// <param name="definition">The unit's movement definition.</param>
    /// <param name="pathfinder">The shared pathfinder of this tick.</param>
    /// <param name="navigationMap">The shared terrain and structure rules.</param>
    /// <param name="pathCache">The shared route cache of this tick.</param>
    /// <param name="units">All living mobile entities of this tick.</param>
    /// <param name="flowFields">The optional shared group-flow-field repository.</param>
    /// <param name="flowFieldGroups">The optional current flow-field group assignment.</param>
    /// <param name="rightOfWay">The tick's decisions on who gives way to whom.</param>
    private static void AssignNavigationPath(
        MobileEntity unit,
        UnitDefinition definition,
        IUnitPathfinder pathfinder,
        UnitNavigationMap navigationMap,
        UnitNavigationPathCache pathCache,
        IReadOnlyList<MobileEntity> units,
        FlowFieldRepository? flowFields,
        FlowFieldGroupCatalog? flowFieldGroups,
        UnitRightOfWay rightOfWay)
    {
        // A tanker driving into its dock, a vehicle driving into its repair bay, and a unit
        // walking out of its factory all follow an explicit path across tiles the navigation map
        // calls blocked. None of them may be replanned.
        bool usesExplicitRoute = unit.IsLeavingProducer ||
            unit.RepairEntryOrigin.HasValue ||
            unit is Vehicle
            {
                IsUsingExplicitDockingRoute: true,
            };
        int repathInterval = unit.MovementGroupId == 0
            ? RepathIntervalInBlockedTicks
            : GroupRepathIntervalInBlockedTicks;
        bool isRetryTick = unit.BlockedMovementTicks == 0 ||
            unit.BlockedMovementTicks % repathInterval == 0;

        // Paths never cross structures, so a next waypoint inside one means that a building was
        // placed on the route after it was planned. Without a new route the unit drives into the
        // new footprint and stays trapped there.
        bool isRouteBuiltOver = !usesExplicitRoute &&
            unit.NavigationPath.Count > 0 &&
            navigationMap.IsStructureCell(definition, UnitNavigationGrid.GetCell(unit.NavigationPath[0]));

        // Of two units blocking each other only one dodges: the yielding unit drives its
        // escape route, and the unit it yields to waits on its own route.
        bool shouldRepath = !usesExplicitRoute &&
            (isRouteBuiltOver ||
             !rightOfWay.KeepsRoute(unit) &&
             isRetryTick &&
             (unit.NavigationPath.Count == 0 ||
              unit.BlockedMovementTicks >= repathInterval));
        if (shouldRepath)
        {
            IReadOnlyDictionary<Point, NavigationMoveType>? dynamicObstacles =
                unit.BlockedMovementTicks == 0
                ? null
                : CreateDynamicObstacleCells(unit, units);
            Point target = UnitNavigationGrid.GetCell(unit.Destination);
            IReadOnlyList<FixedVector2> completePath;
            IReadOnlyList<FixedVector2> flowPath = [];
            bool shouldFixPath = false;
            bool shouldCachePath = false;
            bool usesFlowField = dynamicObstacles is null &&
                flowFields is not null &&
                flowFieldGroups is not null &&
                flowFieldGroups.TryGetKey(unit.Id, out FlowFieldKey flowFieldKey) &&
                !flowFieldKey.ApproachBounds.Contains(UnitNavigationGrid.GetCell(unit.Position)) &&
                flowFields.GetOrCreate(flowFieldKey, navigationMap, definition)
                    .TryCreateLookAhead(
                        UnitNavigationGrid.GetCell(unit.Position),
                        MaximumNavigationLookAhead,
                        out flowPath);
            if (usesFlowField)
            {
                completePath = flowPath;
                shouldFixPath = true;
            }
            else if (dynamicObstacles is null &&
                pathCache.TryGetPath(
                    unit,
                    definition,
                    target,
                    navigationMap,
                    out IReadOnlyList<FixedVector2> cachedPath))
            {
                completePath = cachedPath;
            }
            else
            {
                IReadOnlyDictionary<Point, int>? congestionCosts = dynamicObstacles is null
                    ? null
                    : UnitCongestionMap.Create(unit, units);
                completePath = pathfinder.FindPath(
                    unit,
                    target,
                    dynamicObstacles,
                    congestionCosts);
                shouldFixPath = dynamicObstacles is null;
                shouldCachePath = dynamicObstacles is null;
            }

            if (shouldFixPath)
            {
                completePath = VehicleNavigationPathFixer.Fix(
                    navigationMap,
                    unit,
                    definition,
                    completePath);
            }
            if (shouldCachePath)
            {
                pathCache.StorePath(unit, definition, target, completePath);
            }

            if (!usesFlowField &&
                dynamicObstacles is null &&
                completePath.Count > 0 &&
                UnitNavigationGrid.GetCell(completePath[^1]) != target)
            {
                unit.AcceptNavigationDestination(completePath[^1]);
            }

            FixedVector2? blockedWaypoint = unit.NavigationPath.Count == 0
                ? null
                : unit.NavigationPath[0];
            unit.SetNavigationPath(completePath.Take(MaximumNavigationLookAhead));
            if (dynamicObstacles is not null && blockedWaypoint is FixedVector2 waypoint)
            {
                rightOfWay.RecordDodge(unit, definition, waypoint, units);
            }
        }
    }

    /// <summary>
    /// Collects the sub-cells ground units occupy or already steer to, indexed by tile.
    /// </summary>
    /// <remarks>
    /// A unit that shares tiles claims its sub-cell as soon as it starts approaching the
    /// tile, so the claims of the previous ticks are part of the snapshot and the units of
    /// this tick see each other's claims in their deterministic processing order.
    /// </remarks>
    /// <param name="units">The living units in deterministic order.</param>
    /// <returns>The occupancy mask of every claimed tile.</returns>
    private static Dictionary<Point, int> CreateSubCellClaims(IReadOnlyList<MobileEntity> units)
    {
        var claims = new Dictionary<Point, int>();
        foreach (MobileEntity unit in units)
        {
            UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
            if (!UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            foreach ((Point cell, int occupiedMask) in
                UnitOccupancyFootprint.EnumerateTiles(definition, unit.Position))
            {
                AddClaim(claims, cell, occupiedMask);
            }

            if (definition.FootprintKind == UnitFootprintKind.SubCell &&
                unit.NavigationPath.Count > 0 &&
                UnitSubCell.IsAligned(unit.NavigationPath[0]))
            {
                AddClaim(
                    claims,
                    UnitNavigationGrid.GetCell(unit.NavigationPath[0]),
                    UnitSubCell.GetMaskBit(UnitSubCell.GetSlot(unit.NavigationPath[0])));
            }
        }

        return claims;
    }

    /// <summary>
    /// Refines the next tile anchor of a unit that shares tiles into a claimed sub-cell.
    /// </summary>
    /// <param name="unit">The unit whose next waypoint is refined.</param>
    /// <param name="subCellClaims">The mutable occupancy and claim map of the tick.</param>
    /// <returns>Whether the tile still had a free sub-cell.</returns>
    private static bool TryClaimNextSubCell(
        MobileEntity unit,
        Dictionary<Point, int> subCellClaims)
    {
        Point cell = UnitNavigationGrid.GetCell(unit.NavigationPath[0]);
        bool isArrival = unit.NavigationPath.Count == 1 &&
            UnitNavigationGrid.GetCell(unit.Destination) == cell;
        int occupiedMask = GetOccupiedMask(unit, cell, subCellClaims);
        int slot = isArrival
            ? SelectArrivalSlot(unit.Destination, occupiedMask)
            : UnitSubCell.SelectFreeSlot(occupiedMask);
        if (slot == UnitSubCell.NoFreeSlot)
        {
            return false;
        }

        FixedVector2 position = UnitSubCell.GetWorldPosition(cell, slot);
        unit.ReplaceNextNavigationWaypoint(position);
        if (isArrival)
        {
            unit.AcceptNavigationDestination(position);
        }

        AddClaim(subCellClaims, cell, UnitSubCell.GetMaskBit(slot));
        return true;
    }

    /// <summary>
    /// Selects the sub-cell a unit comes to rest in at the end of its route.
    /// </summary>
    /// <remarks>
    /// Formation planning already assigns one sub-cell per unit. That assignment is kept
    /// whenever it is still free on arrival, and replaced otherwise, which is what keeps two
    /// separately ordered units from resting on the same sub-cell.
    /// </remarks>
    /// <param name="destination">The requested destination.</param>
    /// <param name="occupiedMask">The occupied sub-cells of the destination tile.</param>
    /// <returns>The selected slot, or no slot when the tile is full.</returns>
    private static int SelectArrivalSlot(FixedVector2 destination, int occupiedMask)
    {
        if (UnitSubCell.IsAligned(destination))
        {
            int requestedSlot = UnitSubCell.GetSlot(destination);
            if ((occupiedMask & UnitSubCell.GetMaskBit(requestedSlot)) == 0)
            {
                return requestedSlot;
            }
        }

        return UnitSubCell.SelectFreeSlot(occupiedMask);
    }

    /// <summary>
    /// Gets the sub-cells of one tile that block a unit, excluding its own occupancy.
    /// </summary>
    /// <param name="unit">The unit the mask is evaluated for.</param>
    /// <param name="cell">The tile whose occupancy is requested.</param>
    /// <param name="subCellClaims">The occupancy and claim map of the tick.</param>
    /// <returns>The blocking occupancy mask of the tile.</returns>
    private static int GetOccupiedMask(
        MobileEntity unit,
        Point cell,
        Dictionary<Point, int> subCellClaims)
    {
        int occupiedMask = subCellClaims.GetValueOrDefault(cell);
        return UnitNavigationGrid.GetCell(unit.Position) == cell
            ? occupiedMask & ~UnitSubCell.GetMaskBit(UnitSubCell.GetSlot(unit.Position))
            : occupiedMask;
    }

    /// <summary>
    /// Adds one occupancy mask to a tile of the claim map.
    /// </summary>
    /// <param name="claims">The mutable claim map.</param>
    /// <param name="cell">The claimed tile.</param>
    /// <param name="occupiedMask">The claimed sub-cells of that tile.</param>
    private static void AddClaim(Dictionary<Point, int> claims, Point cell, int occupiedMask)
    {
        claims.TryGetValue(cell, out int existing);
        claims[cell] = existing | occupiedMask;
    }

    /// <summary>
    /// Creates temporary ground- or air-layer cells occupied by other mobile entities.
    /// </summary>
    /// <remarks>
    /// The pathfinder evaluates whole tiles, so a tile that other units only partially
    /// occupy blocks a unit that needs the complete tile, but not a unit that fits into one
    /// of the remaining sub-cells.
    /// </remarks>
    private static IReadOnlyDictionary<Point, NavigationMoveType> CreateDynamicObstacleCells(
        MobileEntity movingUnit,
        IEnumerable<MobileEntity> units)
    {
        UnitDefinition movingDefinition = UnitDefinitionCatalog.Get(movingUnit.DefinitionId);
        var obstacles = new Dictionary<Point, TileObstacle>();
        if (!UnitOccupancyLayerResolver.OccupiesGround(movingUnit, movingDefinition))
        {
            // A cruising aircraft is blocked by nothing, so it needs no dynamic obstacles.
            return new Dictionary<Point, NavigationMoveType>();
        }

        foreach (MobileEntity unit in units)
        {
            if (unit == movingUnit ||
                !UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition) ||
                !UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
            {
                continue;
            }

            NavigationMoveType moveType = unit.Velocity == FixedVector2.Zero
                ? NavigationMoveType.TemporaryBlock
                : NavigationMoveType.MovingBlock;
            AddOccupancy(obstacles, unit, definition, moveType);
        }

        int weight = UnitOccupancyFootprint.GetOccupancyWeight(movingDefinition);
        var cells = new Dictionary<Point, NavigationMoveType>(obstacles.Count);
        foreach ((Point cell, TileObstacle obstacle) in obstacles)
        {
            if (checked(obstacle.OccupiedSubCells + weight) > UnitSubCell.SlotCount)
            {
                cells[cell] = obstacle.MoveType;
            }
        }

        return cells;
    }

    /// <summary>
    /// Adds the sub-cells one unit occupies to the tiles it stands on.
    /// </summary>
    /// <param name="obstacles">The mutable obstacle map indexed by tile.</param>
    /// <param name="unit">The occupying unit.</param>
    /// <param name="definition">The occupying unit's definition.</param>
    /// <param name="moveType">The classification the unit contributes.</param>
    private static void AddOccupancy(
        IDictionary<Point, TileObstacle> obstacles,
        MobileEntity unit,
        UnitDefinition definition,
        NavigationMoveType moveType)
    {
        int weight = UnitOccupancyFootprint.GetOccupancyWeight(definition);
        Rectangle footprint = UnitOccupancyFootprint.GetTileBounds(definition, unit.Position);
        for (int row = footprint.Top; row < footprint.Bottom; row++)
        {
            for (int column = footprint.Left; column < footprint.Right; column++)
            {
                var cell = new Point(column, row);
                obstacles.TryGetValue(cell, out TileObstacle existing);
                obstacles[cell] = new TileObstacle(
                    checked(existing.OccupiedSubCells + weight),
                    existing.MoveType > moveType ? existing.MoveType : moveType);
            }
        }
    }

    /// <summary>
    /// Stores how much of one tile other mobile entities occupy.
    /// </summary>
    /// <param name="OccupiedSubCells">The number of occupied sub-cells of the tile.</param>
    /// <param name="MoveType">The most restrictive classification of its occupants.</param>
    private readonly record struct TileObstacle(int OccupiedSubCells, NavigationMoveType MoveType);

    /// <summary>
    /// Computes the floor of a 128-bit unsigned square root deterministically.
    /// </summary>
    private static ulong IntegerSquareRoot(UInt128 value)
    {
        UInt128 low = 0;
        UInt128 high = ulong.MaxValue;
        while (low <= high)
        {
            UInt128 middle = low + ((high - low) >> 1);
            UInt128 square = middle * middle;
            if (square == value)
            {
                return (ulong)middle;
            }

            if (square < value)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return (ulong)high;
    }

    /// <summary>
    /// Gets the speed one unit actually travels at.
    /// </summary>
    /// <param name="unit">The moving unit.</param>
    /// <param name="definition">Its unit definition.</param>
    /// <returns>The positive speed, before conversion to pixels per second.</returns>
    /// <remarks>
    /// A modular vehicle built with the speed module travels half again as fast as the same
    /// chassis without it.
    /// </remarks>
    private static int GetMovementSpeed(MobileEntity unit, UnitDefinition definition) =>
        SupportModules.Has(unit, PrototypeSupportModules.Speed)
            ? definition.MovementSpeed * SupportModules.SpeedBonusNumerator /
                SupportModules.SpeedBonusDenominator
            : definition.MovementSpeed;
}
