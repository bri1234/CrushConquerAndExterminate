/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Describes one repair unit's persisted work inside a building.
/// </summary>
internal sealed class BuildingRepairOperationDocument
{
    /// <summary>Gets or sets the owner that supplied the repair unit.</summary>
    public int OwnerId
    {
        get; set;
    }

    /// <summary>Gets or sets the remaining repair callbacks.</summary>
    public int RemainingSteps
    {
        get; set;
    }

    /// <summary>Gets or sets the fractional callback accumulator.</summary>
    public int StepAccumulator
    {
        get; set;
    }
}
