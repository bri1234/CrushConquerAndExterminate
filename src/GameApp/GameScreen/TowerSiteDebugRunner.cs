/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Globalization;
using GameAi.BuildingPlacement.Defense;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Buildings;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>Converts tower-site planning ratings into map overlay geometry.</summary>
internal static class TowerSiteDebugRunner
{
    private const int MaximumEntranceLabels = 3;
    private const int MaximumCliffLabels = 5;
    private const int MaximumRejectionLabels = 3;

    /// <summary>Creates the tower-site preview for a selected camp.</summary>
    /// <param name="site">The selected headquarters site, when one exists.</param>
    /// <param name="chosenSites">The tower sites selected by the planner.</param>
    /// <param name="diagnostics">The ratings captured during that planning run.</param>
    /// <param name="towerDefinitionId">The tower definition used for the search.</param>
    /// <returns>The presentation step for the tower layer.</returns>
    internal static PlacementPlannerDebugStep CreateStep(
        HeadquartersSite? site,
        IReadOnlyList<TowerSite> chosenSites,
        TowerSiteDiagnostics diagnostics,
        int towerDefinitionId)
    {
        ArgumentNullException.ThrowIfNull(chosenSites);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (site is null)
        {
            return new PlacementPlannerDebugStep(
                PlacementPlannerDebugLayer.Towers,
                "Tower site preview",
                "No headquarters site was selected.");
        }

        var rectangles = new List<PlacementPlannerDebugRectangle>();
        var paths = new List<PlacementPlannerDebugPath>();
        var markers = new List<PlacementPlannerDebugMarker>();
        var labels = new List<PlacementPlannerDebugLabel>();
        TowerSiteRating[] ratings = [.. diagnostics.Ratings];
        float minimumEntranceScore = ratings
            .Where(rating => rating.Kind == TowerSiteKind.Entrance && rating.RejectionReason is null)
            .Select(rating => rating.Score)
            .DefaultIfEmpty(0)
            .Min();
        float maximumEntranceScore = ratings
            .Where(rating => rating.Kind == TowerSiteKind.Entrance && rating.RejectionReason is null)
            .Select(rating => rating.Score)
            .DefaultIfEmpty(0)
            .Max();
        float maximumCliffScore = ratings
            .Where(rating => rating.Kind == TowerSiteKind.Cliff && rating.RejectionReason is null)
            .Select(rating => rating.Score)
            .DefaultIfEmpty(1)
            .Max();

        foreach (TowerSiteRating rating in ratings)
        {
            PlacementPlannerDebugStyle style = rating.RejectionReason is not null
                ? PlacementPlannerDebugStyle.Error
                : rating.IsSelected
                    ? PlacementPlannerDebugStyle.Focus
                    : rating.Kind == TowerSiteKind.Cliff
                        ? PlacementPlannerDebugStyle.Defense
                        : PlacementPlannerDebugStyle.Candidate;
            float strength = rating.Kind == TowerSiteKind.Cliff
                ? 0.15f + 0.45f * rating.Score / Math.Max(1, maximumCliffScore)
                : 0.15f + 0.45f * (maximumEntranceScore - rating.Score) /
                    Math.Max(1, maximumEntranceScore - minimumEntranceScore);

            foreach (Point anchor in Anchors(rating))
            {
                if (rating.RejectionReason is null)
                {
                    rectangles.Add(new PlacementPlannerDebugRectangle(
                        style,
                        BuildingDefinitionCatalog.Get(towerDefinitionId).Footprint.GetTileBounds(anchor.X, anchor.Y),
                        Layer: 1,
                        Strength: rating.IsSelected ? 0.8f : strength,
                        DrawBorder: rating.IsSelected));
                }

                markers.Add(new PlacementPlannerDebugMarker(style, anchor, rating.IsSelected ? 6 : 3));
            }

            if (rating.PartnerAnchor is Point partner && rating.RejectionReason is null)
            {
                paths.Add(new PlacementPlannerDebugPath(
                    rating.IsSelected ? PlacementPlannerDebugStyle.Focus : PlacementPlannerDebugStyle.Defense,
                    [rating.Anchor, partner]));
            }
        }

        int entranceNumber = 0;
        foreach (IGrouping<int?, TowerSiteRating> entrance in ratings
                     .Where(rating => rating.Kind == TowerSiteKind.Entrance && rating.RejectionReason is null)
                     .GroupBy(rating => rating.EntranceId))
        {
            entranceNumber++;
            TowerSiteRating[] ranked = [.. entrance.OrderBy(rating => rating.Score)];
            for (int index = 0; index < ranked.Length; index++)
            {
                TowerSiteRating rating = ranked[index];
                if (index >= MaximumEntranceLabels && !rating.IsSelected)
                {
                    continue;
                }

                string score = string.Create(CultureInfo.InvariantCulture,
                    $"E{entranceNumber} #{index + 1} {rating.Score:0.0}");
                labels.Add(new PlacementPlannerDebugLabel(rating.Anchor,
                    rating.IsSelected ? $"{score} SELECTED" : score));
            }
        }

        TowerSiteRating[] cliffs = [.. ratings
            .Where(rating => rating.Kind == TowerSiteKind.Cliff && rating.RejectionReason is null)
            .OrderByDescending(rating => rating.Score)];
        for (int index = 0; index < cliffs.Length; index++)
        {
            TowerSiteRating rating = cliffs[index];
            if (index >= MaximumCliffLabels && !rating.IsSelected)
            {
                continue;
            }

            string score = string.Create(CultureInfo.InvariantCulture, $"C#{index + 1} {rating.Score:0}");
            labels.Add(new PlacementPlannerDebugLabel(rating.Anchor,
                rating.IsSelected ? $"{score} SELECTED" : score));
        }

        labels.AddRange(ratings
            .Where(rating => rating.RejectionReason is not null)
            .GroupBy(rating => rating.RejectionReason)
            .Select(group => group.First())
            .Take(MaximumRejectionLabels)
            .Select(rating => new PlacementPlannerDebugLabel(
                rating.Anchor, $"X {rating.RejectionReason}")));

        PlacementPlannerDebugBuilding[] buildings = [.. chosenSites
            .Select(chosen => new PlacementPlannerDebugBuilding(towerDefinitionId, chosen.Anchor))];
        string message =
            $"{chosenSites.Count} chosen | {ratings.Count(rating => rating.RejectionReason is null)} scored | " +
            $"{ratings.Count(rating => rating.RejectionReason is not null)} rejected | " +
            "E: lower pair cost per entrance (route order); C: more covered tiles | Preview only";
        return new PlacementPlannerDebugStep(
            PlacementPlannerDebugLayer.Towers,
            "Tower site preview",
            message,
            rectangles,
            paths,
            markers,
            labels,
            buildings);
    }

    /// <summary>Lists the one or two tower anchors belonging to a rating.</summary>
    /// <param name="rating">The rated site or pair.</param>
    /// <returns>The rated anchors.</returns>
    private static IEnumerable<Point> Anchors(TowerSiteRating rating)
    {
        yield return rating.Anchor;
        if (rating.PartnerAnchor is Point partner)
        {
            yield return partner;
        }
    }
}
