/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Entity;

namespace GameCoreLib.Actions;

/// <summary>
/// Stores one consumed repair unit's remaining deterministic repair work.
/// </summary>
internal sealed class BuildingRepairOperation
{
    /// <summary>Number of repair callbacks.</summary>
    internal const int InitialSteps = 250;

    /// <summary>Hit points restored by each repair callback.</summary>
    internal const int HitPointsPerStep = 10;

    /// <summary>Repair callbacks per second.</summary>
    private const int OriginalStepsPerSecond = 30;

    /// <summary>Gets the owner whose repair unit created the operation.</summary>
    internal int OwnerId
    {
        get;
    }

    /// <summary>Gets the remaining repair callbacks.</summary>
    internal int RemainingSteps
    {
        get; private set;
    }

    /// <summary>Gets the fractional callback accumulator.</summary>
    internal int StepAccumulator
    {
        get; private set;
    }

    /// <summary>
    /// Creates the complete repair work supplied by one entering unit.
    /// </summary>
    /// <param name="ownerId">The positive owner identifier.</param>
    internal BuildingRepairOperation(int ownerId)
        : this(ownerId, InitialSteps, 0)
    {
    }

    /// <summary>
    /// Restores one persisted repair operation.
    /// </summary>
    /// <param name="ownerId">The positive owner identifier.</param>
    /// <param name="remainingSteps">The remaining callbacks.</param>
    /// <param name="stepAccumulator">The fractional callback accumulator.</param>
    internal BuildingRepairOperation(int ownerId, int remainingSteps, int stepAccumulator)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ownerId);
        if (remainingSteps is <= 0 or > InitialSteps)
        {
            throw new ArgumentOutOfRangeException(nameof(remainingSteps));
        }

        if ((uint)stepAccumulator >= GameRules.TicksPerSecond)
        {
            throw new ArgumentOutOfRangeException(nameof(stepAccumulator));
        }

        OwnerId = ownerId;
        RemainingSteps = remainingSteps;
        StepAccumulator = stepAccumulator;
    }

    /// <summary>Advances the repair schedule by one simulation tick.</summary>
    /// <param name="building">The building receiving the repair.</param>
    /// <returns>Whether repair work remains after this tick.</returns>
    internal bool Advance(StructureEntity building)
    {
        ArgumentNullException.ThrowIfNull(building);
        StepAccumulator += OriginalStepsPerSecond;
        while (StepAccumulator >= GameRules.TicksPerSecond && RemainingSteps > 0)
        {
            StepAccumulator -= GameRules.TicksPerSecond;
            RemainingSteps--;
            building.RestoreHitPoints(HitPointsPerStep);
        }

        return RemainingSteps > 0;
    }
}
