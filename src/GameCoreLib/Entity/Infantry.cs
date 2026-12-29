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

namespace GameCoreLib.Entity;

/// <summary>
/// Represents an infantry unit in the game world.
/// </summary>
public sealed class Infantry : MobileEntity
{
    /// <summary>Body angle used at the start of an idle pose.</summary>
    private const byte IdlePoseBodyAngle = 0x80;

    /// <summary>
    /// Gets the tick the next idle action is attempted at, or zero while none is scheduled.
    /// </summary>
    public int NextIdleActionTick
    {
        get; private set;
    }

    /// <summary>Gets what this unit currently shows instead of its standing image.</summary>
    public UnitIdlePoseKind IdlePoseKind
    {
        get; private set;
    }

    /// <summary>Gets the ticks the current pose has been running for.</summary>
    public int IdlePoseElapsedTicks
    {
        get; private set;
    }

    /// <summary>Gets whether an idle pose is currently running.</summary>
    public bool IsPlayingIdlePose => IdlePoseKind != UnitIdlePoseKind.None;

    /// <summary>
    /// Creates an infantry unit with full hit points.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="definitionId">The stable source unit-definition identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    public Infantry(
        FixedVector2 position,
        int maximumHitPoints,
        int ownerId,
        int definitionId,
        int spriteId)
        : base(position, maximumHitPoints, ownerId, definitionId, spriteId)
    {
    }

    /// <summary>
    /// Schedules the tick the next idle action is attempted at.
    /// </summary>
    /// <param name="tick">The positive simulation tick.</param>
    internal void ScheduleIdleAction(int tick)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tick);
        NextIdleActionTick = tick;
    }

    /// <summary>Starts the undirected idle pose facing south.</summary>
    /// <param name="rawAnimationSelector">The direct MOBD selector of the pose.</param>
    internal void BeginIdlePose(int rawAnimationSelector)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rawAnimationSelector);
        if (IsDestroyed || IsPreparingSuicide)
        {
            throw new InvalidOperationException("Only a living idle unit can begin an idle pose.");
        }

        ApplyRotation(IdlePoseBodyAngle);
        RawAnimationSelector = rawAnimationSelector;
        AnimationIndex = 0;
        DirectionTableIndex = -1;
        FrameIndex = 0;
        IdlePoseKind = UnitIdlePoseKind.Pose;
        IdlePoseElapsedTicks = 0;
    }

    /// <summary>Starts the attack pose and holds its first frame.</summary>
    internal void BeginIdleAttackPose()
    {
        if (IsDestroyed || IsPreparingSuicide)
        {
            throw new InvalidOperationException("Only a living idle unit can hold its attack image.");
        }

        IdlePoseKind = UnitIdlePoseKind.AttackPose;
        IdlePoseElapsedTicks = 0;
    }

    /// <summary>Advances the running pose by one deterministic tick.</summary>
    internal void AdvanceIdlePose()
    {
        if (!IsPlayingIdlePose)
        {
            throw new InvalidOperationException("The unit is not playing an idle pose.");
        }

        IdlePoseElapsedTicks = checked(IdlePoseElapsedTicks + 1);
    }

    /// <summary>
    /// Ends a running pose and returns the unit to its directional standing image.
    /// </summary>
    /// <remarks>
    /// Only a living unit may end its pose this way. A dying one has already handed its direct
    /// selector to the death animation, and clearing it here would drop that animation.
    /// </remarks>
    internal void EndIdlePose()
    {
        if (IdlePoseKind == UnitIdlePoseKind.Pose)
        {
            RawAnimationSelector = -1;
            FrameIndex = 0;
        }

        IdlePoseKind = UnitIdlePoseKind.None;
        IdlePoseElapsedTicks = 0;
    }

    /// <summary>
    /// Forgets the idle schedule and pose without touching the visual selector.
    /// </summary>
    internal void ResetIdleBehavior()
    {
        NextIdleActionTick = 0;
        IdlePoseKind = UnitIdlePoseKind.None;
        IdlePoseElapsedTicks = 0;
    }

    /// <summary>
    /// Restores the idle schedule and pose from persisted state.
    /// </summary>
    /// <param name="nextIdleActionTick">The scheduled tick, or zero for none.</param>
    /// <param name="poseKind">The running pose.</param>
    /// <param name="poseElapsedTicks">The elapsed ticks of that pose.</param>
    internal void RestoreIdleBehavior(
        int nextIdleActionTick,
        UnitIdlePoseKind poseKind,
        int poseElapsedTicks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(nextIdleActionTick);
        ArgumentOutOfRangeException.ThrowIfNegative(poseElapsedTicks);
        if (!Enum.IsDefined(poseKind))
        {
            throw new ArgumentOutOfRangeException(nameof(poseKind));
        }

        if (poseKind == UnitIdlePoseKind.None && poseElapsedTicks != 0)
        {
            throw new ArgumentException(
                "A unit without a running pose cannot have elapsed pose ticks.",
                nameof(poseElapsedTicks));
        }

        NextIdleActionTick = nextIdleActionTick;
        IdlePoseKind = poseKind;
        IdlePoseElapsedTicks = poseElapsedTicks;
    }
}
