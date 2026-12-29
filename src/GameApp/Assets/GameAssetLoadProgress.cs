/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

namespace GameApp.Assets;

/// <summary>
/// Describes completed units of one background game-asset load.
/// </summary>
internal readonly record struct GameAssetLoadProgress
{
    /// <summary>Gets the number of completed load units.</summary>
    internal int CompletedUnits
    {
        get;
    }

    /// <summary>Gets the total number of load units.</summary>
    internal int TotalUnits
    {
        get;
    }

    /// <summary>Gets the completed fraction in the inclusive range from zero to one.</summary>
    internal float Fraction => (float)CompletedUnits / TotalUnits;

    /// <summary>
    /// Creates one validated progress snapshot.
    /// </summary>
    /// <param name="completedUnits">The number of completed load units.</param>
    /// <param name="totalUnits">The total number of load units.</param>
    internal GameAssetLoadProgress(int completedUnits, int totalUnits)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(totalUnits, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(completedUnits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(completedUnits, totalUnits);
        CompletedUnits = completedUnits;
        TotalUnits = totalUnits;
    }
}
