/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameAi.BuildingPlacement.Oil;

/// <summary>Orders oil sources by observed danger, protection by the camp, and terrain defense.</summary>
/// <param name="IsThreatened">Whether a visible enemy can threaten the source's surroundings.</param>
/// <param name="IsInsideCamp">Whether the extractor fits inside the nearby camp region, away from entrances.</param>
/// <param name="IsAtCampEdge">
/// Whether the extractor stands in the camp region next to an entrance without cutting it off
/// (<see cref="CampEdgeOilSources"/>). Only the expansion rates this; the headquarters site selection never sets it.
/// </param>
/// <param name="DefenseScore">The defense rating of the source's own terrain region.</param>
public readonly record struct OilPatchSafety(bool IsThreatened, bool IsInsideCamp, bool IsAtCampEdge,
    double DefenseScore) : IComparable<OilPatchSafety>
{
    /// <summary>Sorts safer sources first, before any distance or economic tie-breaker.</summary>
    /// <remarks>
    /// A source at the camp's edge comes before every source outside the camp region, whatever that region's
    /// defense rating, because the camp protects the edge but not a foreign region.
    /// </remarks>
    public int CompareTo(OilPatchSafety other)
    {
        int result = IsThreatened.CompareTo(other.IsThreatened);
        if (result != 0)
        {
            return result;
        }

        result = other.IsInsideCamp.CompareTo(IsInsideCamp);
        if (result != 0)
        {
            return result;
        }

        result = other.IsAtCampEdge.CompareTo(IsAtCampEdge);
        return result != 0 ? result : other.DefenseScore.CompareTo(DefenseScore);
    }
}
