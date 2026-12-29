/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Defense;

/// <summary>One scored tower site or entrance pair observed during planning.</summary>
/// <param name="Kind">The kind of defense site.</param>
/// <param name="Anchor">The first tower anchor.</param>
/// <param name="PartnerAnchor">The second entrance-flank anchor, when present.</param>
/// <param name="Score">Entrance distance cost or number of covered low tiles.</param>
/// <param name="RejectionReason">Why the scored site was rejected, or null when it remains a candidate.</param>
/// <param name="IsSelected">Whether the planner chose this candidate.</param>
/// <param name="EntranceId">The entrance whose flanks were rated, when applicable.</param>
public sealed record TowerSiteRating(
    TowerSiteKind Kind, Point Anchor, Point? PartnerAnchor, float Score, string? RejectionReason = null,
    bool IsSelected = false, int? EntranceId = null);

/// <summary>Collects a bounded diagnostic trace from the tower-site planners.</summary>
public sealed class TowerSiteDiagnostics
{
    private const int MaximumRejectedRatings = 24;
    private readonly List<TowerSiteRating> _ratings = [];

    /// <summary>Gets the scored positions recorded during the planning run.</summary>
    public IReadOnlyList<TowerSiteRating> Ratings => _ratings;

    /// <summary>Records a rating, replacing an earlier result for the same site when validation finishes.</summary>
    /// <param name="rating">The current rating and validation result.</param>
    internal void Record(TowerSiteRating rating)
    {
        int index = _ratings.FindIndex(existing => existing.Kind == rating.Kind &&
            existing.Anchor == rating.Anchor && existing.PartnerAnchor == rating.PartnerAnchor &&
            existing.EntranceId == rating.EntranceId);
        if (index >= 0)
        {
            _ratings[index] = rating;
            return;
        }

        if (rating.RejectionReason is not null &&
            _ratings.Count(existing => existing.RejectionReason is not null) >= MaximumRejectedRatings)
        {
            return;
        }

        _ratings.Add(rating);
    }
}
