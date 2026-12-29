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
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Actions;

/// <summary>Controls turns, poses and short movements of idle infantry.</summary>
internal sealed class UnitIdleBehaviorSystem
{
    /// <summary>Idle scheduling steps per second.</summary>
    private const int OriginalTicksPerSecond = 30;

    /// <summary>Exclusive upper bound on the delay before the first idle action.</summary>
    private const int OriginalFirstActionSpreadTicks = 256;

    /// <summary>The fixed part of the distance between two idle actions.</summary>
    private const int OriginalActionIntervalTicks = 300;

    /// <summary>The exclusive random part of the distance between two idle actions.</summary>
    private const int OriginalActionSpreadTicks = 512;

    /// <summary>Duration of the held attack pose.</summary>
    private const int OriginalAttackPoseHoldTicks = 61;

    /// <summary>
    /// The largest delay before the first action, in simulation ticks.
    /// </summary>
    private const int MaximumFirstActionDelayTicks =
        OriginalFirstActionSpreadTicks * GameRules.TicksPerSecond / OriginalTicksPerSecond;

    private const int ActionIntervalTicks =
        OriginalActionIntervalTicks * GameRules.TicksPerSecond / OriginalTicksPerSecond;

    /// <summary>The largest random addition between two actions, in simulation ticks.</summary>
    private const int MaximumActionDelayTicks =
        OriginalActionSpreadTicks * GameRules.TicksPerSecond / OriginalTicksPerSecond;

    private const int AttackPoseHoldTicks =
        OriginalAttackPoseHoldTicks * GameRules.TicksPerSecond / OriginalTicksPerSecond;

    /// <summary>The exclusive bound of the value the action is selected with.</summary>
    private const int ActionSelectionBound = 0x400;

    /// <summary>Range divided among available idle actions.</summary>
    private const int ActionSelectionRange = 0x3FF;

    /// <summary>The angle one turn step covers, an eighth of the full circle.</summary>
    private const int BodyAngleStep = 0x20;

    /// <summary>One in this many started poses of a spreading definition pulls its neighbours in.</summary>
    private const int PoseSpreadChance = 32;

    /// <summary>The tile radius around a spreading unit, a five by five block.</summary>
    private const int PoseSpreadRadiusInTiles = 2;

    private readonly GameMap _map;
    private Dictionary<Point, int>? _groundOccupancy;
    private int _tick;

    /// <summary>
    /// Creates the deterministic idle-behaviour system for one gameplay state.
    /// </summary>
    /// <param name="map">The map containing the infantry.</param>
    /// <param name="currentTick">The completed simulation tick.</param>
    internal UnitIdleBehaviorSystem(GameMap map, int currentTick)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegative(currentTick);
        _map = map;
        _tick = currentTick;
    }

    /// <summary>
    /// Advances the idle schedule and any running pose of every infantry unit once.
    /// </summary>
    internal void AdvanceTick()
    {
        _tick = checked(_tick + 1);

        // The order matters because a spreading pose reaches other units of the same tick.
        foreach (Infantry unit in _map.Entities
            .OfType<Infantry>()
            .OrderBy(unit => unit.Id)
            .ToArray())
        {
            AdvanceUnit(unit);
        }
    }

    /// <summary>
    /// Advances one infantry unit through its idle schedule.
    /// </summary>
    /// <param name="unit">The unit to advance.</param>
    private void AdvanceUnit(Infantry unit)
    {
        if (!UnitIdleBehaviorCatalog.TryGet(unit.DefinitionId, out UnitIdleBehavior? behavior))
        {
            return;
        }

        if (unit.IsDestroyed || unit.DestructionPhase != DestructionPhase.None)
        {
            // The death sequence owns the direct selector from here on, so the pose is dropped
            // without touching it.
            unit.ResetIdleBehavior();
            return;
        }

        if (unit.IsPlayingIdlePose)
        {
            AdvancePose(unit, behavior);
            return;
        }

        if (!IsIdle(unit))
        {
            unit.ResetIdleBehavior();
            return;
        }

        if (unit.NextIdleActionTick == 0)
        {
            // Use a shorter delay for the first idle action.
            unit.ScheduleIdleAction(
                checked(_tick + unit.NextRandomBelow(MaximumFirstActionDelayTicks + 1)));
            return;
        }

        if (_tick <= unit.NextIdleActionTick)
        {
            return;
        }

        unit.ScheduleIdleAction(checked(
            _tick + ActionIntervalTicks + unit.NextRandomBelow(MaximumActionDelayTicks + 1)));
        PerformAction(unit, behavior);
    }

    /// <summary>
    /// Runs one tick of a pose and ends it after one complete playback.
    /// </summary>
    /// <param name="unit">The posing unit.</param>
    /// <param name="behavior">Its idle behaviour.</param>
    private static void AdvancePose(Infantry unit, UnitIdleBehavior behavior)
    {
        // New orders, firing and loading interrupt an idle pose.
        if (!IsIdle(unit))
        {
            unit.EndIdlePose();
            return;
        }

        unit.AdvanceIdlePose();
        int durationTicks = unit.IdlePoseKind == UnitIdlePoseKind.AttackPose
            ? AttackPoseHoldTicks
            : behavior.Pose?.DurationTicks ?? 0;
        if (unit.IdlePoseElapsedTicks >= durationTicks)
        {
            unit.EndIdlePose();
        }
    }

    /// <summary>
    /// Selects and runs one of the available idle actions.
    /// </summary>
    /// <param name="unit">The idle unit.</param>
    /// <param name="behavior">Its idle behaviour.</param>
    private void PerformAction(Infantry unit, UnitIdleBehavior behavior)
    {
        Point cell = UnitNavigationGrid.GetCell(unit.Position);
        int occupiedMask = GetGroundOccupancy().GetValueOrDefault(cell);

        // Turning either way is always available; the remaining choices depend on the
        // definition and on whether the tile still has a free sub-cell.
        var actions = new List<IdleAction>(5)
        {
            IdleAction.TurnClockwise,
            IdleAction.TurnCounterClockwise,
        };
        if (behavior.Pose is not null)
        {
            actions.Add(IdleAction.Pose);
        }

        if (behavior.HasAttackPose)
        {
            actions.Add(IdleAction.AttackPose);
        }

        if (occupiedMask != UnitSubCell.FullMask)
        {
            actions.Add(IdleAction.ChangeSubCell);
        }

        int selection = unit.NextRandomBelow(ActionSelectionBound);
        int index = selection / (ActionSelectionRange / actions.Count);
        if (index >= actions.Count)
        {
            return;
        }

        switch (actions[index])
        {
            case IdleAction.TurnClockwise:
                unit.ApplyRotation(unchecked((byte)(unit.BodyAngle + BodyAngleStep)));
                break;

            case IdleAction.TurnCounterClockwise:
                unit.ApplyRotation(unchecked((byte)(unit.BodyAngle - BodyAngleStep)));
                break;

            case IdleAction.Pose:
                BeginPose(unit, behavior);
                break;

            case IdleAction.AttackPose:
                unit.BeginIdleAttackPose();
                break;

            case IdleAction.ChangeSubCell:
                ChangeSubCell(unit, cell, occupiedMask);
                break;

            default:
                throw new InvalidOperationException(
                    $"Unit {unit.Id} selected unsupported idle action {actions[index]}.");
        }
    }

    /// <summary>
    /// Starts the pose of one unit and occasionally that of its neighbours.
    /// </summary>
    /// <param name="unit">The posing unit.</param>
    /// <param name="behavior">Its idle behaviour, which owns the pose.</param>
    private void BeginPose(Infantry unit, UnitIdleBehavior behavior)
    {
        UnitIdlePoseAnimation pose = behavior.Pose
            ?? throw new InvalidOperationException(
                $"Definition {behavior.DefinitionId} has no idle pose.");
        unit.BeginIdlePose(pose.Selector);
        if (behavior.SpreadsPose && unit.NextRandomBelow(PoseSpreadChance) == 0)
        {
            SpreadPose(unit, pose);
        }
    }

    /// <summary>
    /// Pulls every idle neighbour of the same definition into the same pose.
    /// </summary>
    /// <param name="unit">The unit that started the pose.</param>
    /// <param name="pose">The pose every participant plays.</param>
    private void SpreadPose(Infantry unit, UnitIdlePoseAnimation pose)
    {
        Point cell = UnitNavigationGrid.GetCell(unit.Position);
        foreach (Infantry other in _map.Entities
            .OfType<Infantry>()
            .Where(other =>
                other.Id != unit.Id &&
                other.DefinitionId == unit.DefinitionId &&
                !other.IsDestroyed &&
                other.DestructionPhase == DestructionPhase.None &&
                !other.IsPlayingIdlePose &&
                IsIdle(other))
            .OrderBy(other => other.Id))
        {
            Point otherCell = UnitNavigationGrid.GetCell(other.Position);
            if (Math.Abs(otherCell.X - cell.X) <= PoseSpreadRadiusInTiles &&
                Math.Abs(otherCell.Y - cell.Y) <= PoseSpreadRadiusInTiles)
            {
                other.BeginIdlePose(pose.Selector);
            }
        }
    }

    /// <summary>
    /// Walks a unit to another sub-cell of the tile it already stands on.
    /// </summary>
    /// <param name="unit">The unit changing its place.</param>
    /// <param name="cell">The tile it stands on.</param>
    /// <param name="occupiedMask">The occupied sub-cells of that tile, the unit's own included.</param>
    private static void ChangeSubCell(Infantry unit, Point cell, int occupiedMask)
    {
        int slot = UnitSubCell.GetSlot(unit.Position);
        int othersMask = occupiedMask & ~UnitSubCell.GetMaskBit(slot);
        int target = (slot + unit.NextRandomBelow(UnitSubCell.SlotCount) - 1) &
            (UnitSubCell.SlotCount - 1);
        if ((othersMask & UnitSubCell.GetMaskBit(target)) != 0)
        {
            target = UnitSubCell.SelectFreeSlot(othersMask);
        }

        if (target == slot)
        {
            return;
        }

        // Face the selected sub-cell immediately to stay on a compass heading.
        FixedVector2 position = UnitSubCell.GetWorldPosition(cell, target);
        unit.ApplyRotation(KkndDirectionAngle.FromVector(
            position.X.RawValue - unit.Position.X.RawValue,
            position.Y.RawValue - unit.Position.Y.RawValue,
            unit.BodyAngle));
        unit.AssignDestination(position);
    }

    /// <summary>
    /// Gets the sub-cells every ground unit occupies, indexed by navigation cell.
    /// </summary>
    /// <remarks>
    /// The map is built at most once per tick, and only when a unit actually reaches its
    /// action: at one action every ten seconds and more per unit, most ticks need none.
    /// </remarks>
    /// <returns>The occupancy masks of this tick.</returns>
    private Dictionary<Point, int> GetGroundOccupancy()
    {
        if (_groundOccupancy is not null)
        {
            return _groundOccupancy;
        }

        _groundOccupancy = [];
        foreach (MobileEntity occupant in _map.Entities.OfType<MobileEntity>())
        {
            if (occupant.IsDestroyed ||
                !UnitDefinitionCatalog.TryGet(occupant.DefinitionId, out UnitDefinition? definition) ||
                !UnitOccupancyLayerResolver.OccupiesGround(occupant, definition))
            {
                continue;
            }

            foreach ((Point cell, int occupiedMask) in
                UnitOccupancyFootprint.EnumerateTiles(definition, occupant.Position))
            {
                _groundOccupancy[cell] = _groundOccupancy.GetValueOrDefault(cell) | occupiedMask;
            }
        }

        return _groundOccupancy;
    }

    /// <summary>
    /// Gets whether one unit is doing nothing that an idle action would interrupt.
    /// </summary>
    /// <param name="unit">The unit to classify.</param>
    /// <returns>Whether it stands still with no order and no shot pending.</returns>
    private static bool IsIdle(Infantry unit) =>
        !unit.IsDormant &&
        unit.PendingActionKind is null &&
        unit.ContainerEntityId is null &&
        !unit.IsPreparingSuicide &&
        !unit.IsLeavingProducer &&
        !unit.IsFiring &&
        unit.AttackCooldownTicks == 0 &&
        unit.NavigationPath.Count == 0 &&
        unit.Velocity == FixedVector2.Zero &&
        unit.Position == unit.Destination;

    /// <summary>Identifies one action an idle unit can take.</summary>
    private enum IdleAction
    {
        /// <summary>Turn the body one eighth of a circle clockwise.</summary>
        TurnClockwise,

        /// <summary>Turn the body one eighth of a circle counter-clockwise.</summary>
        TurnCounterClockwise,

        /// <summary>Play the undirected idle pose.</summary>
        Pose,

        /// <summary>Hold the frozen attack image.</summary>
        AttackPose,

        /// <summary>Step to another sub-cell of the same tile.</summary>
        ChangeSubCell,
    }
}
