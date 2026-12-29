/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameAi.BuildingPlacement.Defense;

/// <summary>Configures the bounded search for camp entrances and defense-tower sites.</summary>
/// <param name="EntranceRadiusInTiles">The maximum distance between the headquarters and a defended entrance.</param>
/// <param name="SearchRadiusInTiles">The search radius around an entrance.</param>
/// <param name="MaximumCandidatesPerFlank">The maximum number of retained candidates on each flank.</param>
/// <param name="MinimumFlankDistance">The minimum signed distance from the passage center line.</param>
/// <param name="PassageClearanceInTiles">The clearance kept around every passage tile.</param>
/// <param name="MaximumOutwardDistanceInTiles">The maximum distance a tower may stand outside the passage mouth.</param>
public sealed record DefenseTowerSiteOptions(
    int EntranceRadiusInTiles = 32,
    int SearchRadiusInTiles = 10,
    int MaximumCandidatesPerFlank = 8,
    float MinimumFlankDistance = 1.5f,
    int PassageClearanceInTiles = 1,
    int MaximumOutwardDistanceInTiles = 3)
{
    /// <summary>Gets the default defense-tower search options.</summary>
    public static DefenseTowerSiteOptions Default { get; } = new();

    /// <summary>Validates every bounded-search option.</summary>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(EntranceRadiusInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(SearchRadiusInTiles);
        ArgumentOutOfRangeException.ThrowIfLessThan(MaximumCandidatesPerFlank, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(MinimumFlankDistance);
        ArgumentOutOfRangeException.ThrowIfNegative(PassageClearanceInTiles);
        ArgumentOutOfRangeException.ThrowIfNegative(MaximumOutwardDistanceInTiles);
    }
}
