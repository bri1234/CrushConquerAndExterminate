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

using GameCoreLib.Entity;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Resolves proposed unit steps in dependency order and breaks deterministic movement cycles.
/// </summary>
internal sealed class UnitMovementConflictResolver
{
    private const int CycleDetourBlockedTicks = 10;
    private const int SameGroupCycleDetourBlockedTicks = 20;

    private readonly UnitNavigationMap _navigationMap;
    private readonly CongestionDetourPlanner _detourPlanner;

    /// <summary>
    /// Creates a resolver over the current static navigation snapshot.
    /// </summary>
    /// <param name="navigationMap">The shared terrain and structure rules.</param>
    internal UnitMovementConflictResolver(UnitNavigationMap navigationMap)
    {
        ArgumentNullException.ThrowIfNull(navigationMap);
        _navigationMap = navigationMap;
        _detourPlanner = new CongestionDetourPlanner(navigationMap);
    }

    /// <summary>
    /// Applies every compatible intention, allowing a vacated-cell chain to advance in one tick.
    /// </summary>
    /// <param name="units">Units in deterministic blockage-priority order.</param>
    /// <param name="intentions">The corresponding proposed movement steps.</param>
    internal void Resolve(
        IReadOnlyList<MobileEntity> units,
        IReadOnlyList<UnitMovementIntention?> intentions)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(intentions);
        if (units.Count != intentions.Count)
        {
            throw new ArgumentException("Every unit must have exactly one movement intention.");
        }

        var reservations = new CellReservations(units);
        var pending = new List<MovementCandidate>();
        for (int index = 0; index < units.Count; index++)
        {
            if (intentions[index] is not UnitMovementIntention intention)
            {
                continue;
            }

            MobileEntity unit = units[index];
            if (intention.IsRotationOnly)
            {
                unit.ApplyRotation(intention.BodyAngle);
                continue;
            }

            UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
            pending.Add(new MovementCandidate(
                unit,
                definition,
                UnitOccupancyLayerResolver.OccupiesGround(unit, definition),
                intention,
                GetFootprint(unit.Position, definition),
                GetFootprint(intention.Position, definition)));
        }

        bool madeProgress;
        do
        {
            madeProgress = false;
            var remaining = new List<MovementCandidate>(pending.Count);
            foreach (MovementCandidate candidate in pending)
            {
                if (!candidate.OccupiesGround)
                {
                    // A cruising aircraft holds no cell, so nothing reserves or blocks it.
                    ApplyMovement(candidate);
                    madeProgress = true;
                    continue;
                }

                int weight = UnitOccupancyFootprint.GetOccupancyWeight(candidate.Definition);
                reservations.Remove(candidate.CurrentFootprint, weight);
                if (!reservations.CanMove(candidate.CurrentFootprint, candidate.TargetFootprint, weight) &&
                    !CanEnterByCrushing(candidate, units))
                {
                    reservations.Add(candidate.CurrentFootprint, weight);
                    remaining.Add(candidate);
                    continue;
                }

                ApplyMovement(candidate);
                reservations.Add(candidate.TargetFootprint, weight);
                madeProgress = true;
            }

            pending = remaining;
        }
        while (madeProgress && pending.Count > 0);

        foreach (MovementCandidate candidate in pending)
        {
            candidate.Unit.RegisterBlockedMovement();
        }

        AssignCycleDetours(pending, units);
    }

    /// <summary>
    /// Gets whether a vehicle is blocked exclusively by enemy infantry it may run over.
    /// </summary>
    /// <param name="candidate">The prospective vehicle movement.</param>
    /// <param name="units">All living mobile entities in the tick.</param>
    /// <returns>Whether crushing may resolve the otherwise blocked destination.</returns>
    private bool CanEnterByCrushing(
        MovementCandidate candidate,
        IReadOnlyList<MobileEntity> units)
    {
        if (candidate.Unit is not Vehicle vehicle || !candidate.OccupiesGround)
        {
            return false;
        }

        bool foundVictim = false;
        foreach (MobileEntity blocker in units)
        {
            if (ReferenceEquals(blocker, vehicle))
            {
                continue;
            }

            UnitDefinition blockerDefinition = UnitDefinitionCatalog.Get(blocker.DefinitionId);
            if (!UnitOccupancyLayerResolver.OccupiesGround(blocker, blockerDefinition) ||
                !candidate.TargetFootprint.Intersects(GetFootprint(blocker.Position, blockerDefinition)))
            {
                continue;
            }

            if (blocker is not Infantry || _navigationMap.AreAllied(blocker.OwnerId, vehicle.OwnerId))
            {
                return false;
            }

            foundVictim = true;
        }

        return foundVictim;
    }

    /// <summary>
    /// Assigns local escape routes to every lower-priority member of a dependency cycle.
    /// </summary>
    /// <param name="pending">The movement candidates still blocked after dependency resolution.</param>
    /// <param name="units">All living mobile entities.</param>
    private void AssignCycleDetours(
        IReadOnlyList<MovementCandidate> pending,
        IReadOnlyList<MobileEntity> units)
    {
        if (pending.Count < 2)
        {
            return;
        }

        int[][] dependencies = CreateDependencies(pending);
        IReadOnlyList<int[]> cycles = FindStronglyConnectedCycles(dependencies);
        var claimedEscapeCells = new HashSet<Point>();
        foreach (int[] cycle in cycles.OrderBy(component => component.Min()))
        {
            int winnerIndex = cycle.Min();
            MobileEntity winner = pending[winnerIndex].Unit;
            foreach (int candidateIndex in cycle.Order().Where(index => index != winnerIndex))
            {
                MobileEntity yieldingUnit = pending[candidateIndex].Unit;
                int requiredBlockedTicks = yieldingUnit.MovementGroupId != 0 &&
                    yieldingUnit.MovementGroupId == winner.MovementGroupId
                    ? SameGroupCycleDetourBlockedTicks
                    : CycleDetourBlockedTicks;
                if (yieldingUnit.BlockedMovementTicks < requiredBlockedTicks ||
                    yieldingUnit.IsLeavingProducer ||
                    yieldingUnit.RepairEntryOrigin.HasValue ||
                    yieldingUnit is Vehicle
                    {
                        IsUsingExplicitDockingRoute: true,
                    })
                {
                    continue;
                }

                _detourPlanner.TryAssignDetour(
                    yieldingUnit,
                    winner,
                    units,
                    claimedEscapeCells);
            }
        }
    }

    /// <summary>
    /// Creates directed wait-for edges between still-blocked movement candidates.
    /// </summary>
    /// <param name="pending">The candidates to inspect.</param>
    /// <returns>Stable dependency indexes for every candidate.</returns>
    private static int[][] CreateDependencies(IReadOnlyList<MovementCandidate> pending)
    {
        var dependencies = new int[pending.Count][];
        for (int sourceIndex = 0; sourceIndex < pending.Count; sourceIndex++)
        {
            MovementCandidate source = pending[sourceIndex];
            var targets = new List<int>();
            for (int targetIndex = 0; targetIndex < pending.Count; targetIndex++)
            {
                if (sourceIndex == targetIndex)
                {
                    continue;
                }

                MovementCandidate target = pending[targetIndex];
                if (source.OccupiesGround &&
                    target.OccupiesGround &&
                    source.TargetFootprint.Intersects(target.CurrentFootprint))
                {
                    targets.Add(targetIndex);
                }
            }

            dependencies[sourceIndex] = targets.ToArray();
        }

        return dependencies;
    }

    /// <summary>
    /// Finds dependency components containing more than one mutually waiting candidate.
    /// </summary>
    /// <param name="dependencies">The stable wait-for graph.</param>
    /// <returns>All strongly connected cyclic components.</returns>
    private static IReadOnlyList<int[]> FindStronglyConnectedCycles(int[][] dependencies)
    {
        int nextIndex = 0;
        int[] indexes = Enumerable.Repeat(-1, dependencies.Length).ToArray();
        var lowLinks = new int[dependencies.Length];
        var onStack = new bool[dependencies.Length];
        var stack = new Stack<int>();
        var cycles = new List<int[]>();

        for (int vertex = 0; vertex < dependencies.Length; vertex++)
        {
            if (indexes[vertex] < 0)
            {
                Visit(vertex);
            }
        }

        return cycles;

        void Visit(int vertex)
        {
            indexes[vertex] = nextIndex;
            lowLinks[vertex] = nextIndex;
            nextIndex++;
            stack.Push(vertex);
            onStack[vertex] = true;

            foreach (int target in dependencies[vertex])
            {
                if (indexes[target] < 0)
                {
                    Visit(target);
                    lowLinks[vertex] = Math.Min(lowLinks[vertex], lowLinks[target]);
                }
                else if (onStack[target])
                {
                    lowLinks[vertex] = Math.Min(lowLinks[vertex], indexes[target]);
                }
            }

            if (lowLinks[vertex] != indexes[vertex])
            {
                return;
            }

            var component = new List<int>();
            int member;
            do
            {
                member = stack.Pop();
                onStack[member] = false;
                component.Add(member);
            }
            while (member != vertex);

            if (component.Count > 1)
            {
                component.Sort();
                cycles.Add(component.ToArray());
            }
        }
    }

    /// <summary>
    /// Applies one accepted translation and completes a consumed waypoint when necessary.
    /// </summary>
    /// <param name="candidate">The accepted movement candidate.</param>
    private static void ApplyMovement(MovementCandidate candidate)
    {
        MobileEntity unit = candidate.Unit;
        UnitMovementIntention movement = candidate.Intention;
        unit.ApplyMovement(movement.Position, movement.Velocity, movement.BodyAngle);
        if (!movement.ReachesWaypoint)
        {
            return;
        }

        unit.CompleteNavigationWaypoint();
        if (unit.NavigationPath.Count != 0)
        {
            return;
        }

        if (unit.Position == unit.Destination)
        {
            unit.CompleteMovement();
        }
        else
        {
            unit.StopMovement();
        }
    }

    /// <summary>
    /// Resolves the tiles one unit covers at a world position.
    /// </summary>
    /// <param name="position">The world-space anchor.</param>
    /// <param name="definition">The unit's navigation definition.</param>
    /// <returns>The covered tile bounds.</returns>
    private static Rectangle GetFootprint(FixedVector2 position, UnitDefinition definition) =>
        UnitOccupancyFootprint.GetTileBounds(definition, position);

    /// <summary>
    /// Stores precomputed data for one unresolved translation.
    /// </summary>
    /// <param name="Unit">The moving unit.</param>
    /// <param name="Definition">The unit definition.</param>
    /// <param name="OccupiesGround">Whether the unit currently blocks the cells it covers.</param>
    /// <param name="Intention">The proposed movement step.</param>
    /// <param name="CurrentFootprint">The currently reserved tiles.</param>
    /// <param name="TargetFootprint">The tiles requested by the step.</param>
    private sealed record MovementCandidate(
        MobileEntity Unit,
        UnitDefinition Definition,
        bool OccupiesGround,
        UnitMovementIntention Intention,
        Rectangle CurrentFootprint,
        Rectangle TargetFootprint);

    /// <summary>
    /// Counts the occupied sub-cells of every tile in the single ground occupancy grid.
    /// </summary>
    /// <remarks>
    /// A tile holds four sub-cells. A unit that shares tiles takes one of them and a
    /// whole-tile unit takes all four, so both rules are the same capacity check. Which
    /// sub-cell a unit ends up in follows from its position and is not reserved here, which
    /// is what lets a unit cross an occupied sub-cell on its way into a tile.
    /// </remarks>
    private sealed class CellReservations
    {
        private readonly Dictionary<Point, int> _ground = [];

        /// <summary>
        /// Creates reservations from the footprints of all units resting on the ground.
        /// </summary>
        /// <param name="units">The living units to reserve.</param>
        internal CellReservations(IEnumerable<MobileEntity> units)
        {
            foreach (MobileEntity unit in units)
            {
                UnitDefinition definition = UnitDefinitionCatalog.Get(unit.DefinitionId);
                if (!UnitOccupancyLayerResolver.OccupiesGround(unit, definition))
                {
                    continue;
                }

                Add(
                    GetFootprint(unit.Position, definition),
                    UnitOccupancyFootprint.GetOccupancyWeight(definition));
            }
        }

        /// <summary>
        /// Gets whether newly entered tiles have room, allowing existing overlap to separate.
        /// </summary>
        /// <remarks>A fractional first step often retains the same tiles. Rejecting that step
        /// because the units already overlap would prevent either unit from ever leaving.</remarks>
        /// <param name="currentFootprint">The tiles the unit already occupies.</param>
        /// <param name="footprint">The prospective tile footprint.</param>
        /// <param name="weight">The number of sub-cells the unit takes per tile.</param>
        /// <returns>Whether the unit fits into every tile of the footprint.</returns>
        internal bool CanMove(Rectangle currentFootprint, Rectangle footprint, int weight)
        {
            for (int row = footprint.Top; row < footprint.Bottom; row++)
            {
                for (int column = footprint.Left; column < footprint.Right; column++)
                {
                    _ground.TryGetValue(new Point(column, row), out int occupied);
                    if (checked(occupied + weight) > UnitSubCell.SlotCount && !currentFootprint.Contains(column, row))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Adds a footprint to the ground occupancy grid.
        /// </summary>
        /// <param name="footprint">The tile footprint to reserve.</param>
        /// <param name="weight">The number of sub-cells the unit takes per tile.</param>
        internal void Add(Rectangle footprint, int weight)
        {
            for (int row = footprint.Top; row < footprint.Bottom; row++)
            {
                for (int column = footprint.Left; column < footprint.Right; column++)
                {
                    var cell = new Point(column, row);
                    _ground.TryGetValue(cell, out int occupied);
                    _ground[cell] = checked(occupied + weight);
                }
            }
        }

        /// <summary>
        /// Removes a footprint from the ground occupancy grid.
        /// </summary>
        /// <param name="footprint">The tile footprint to release.</param>
        /// <param name="weight">The number of sub-cells the unit takes per tile.</param>
        internal void Remove(Rectangle footprint, int weight)
        {
            for (int row = footprint.Top; row < footprint.Bottom; row++)
            {
                for (int column = footprint.Left; column < footprint.Right; column++)
                {
                    var cell = new Point(column, row);
                    if (!_ground.TryGetValue(cell, out int occupied) || occupied < weight)
                    {
                        throw new InvalidOperationException("A unit reservation is missing.");
                    }

                    if (occupied == weight)
                    {
                        _ground.Remove(cell);
                    }
                    else
                    {
                        _ground[cell] = occupied - weight;
                    }
                }
            }
        }
    }
}
