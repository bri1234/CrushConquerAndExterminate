/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Defense;

/// <summary>Contains the bot-independent state required to search defense-tower sites.</summary>
/// <param name="TowerDefinitionId">The tower definition to place.</param>
/// <param name="Entrance">The entrance whose flanks are searched.</param>
/// <param name="CampLayout">The buildings belonging to the defended camp.</param>
/// <param name="Obstacles">Planned buildings outside the defended camp.</param>
/// <param name="ReservedAreas">Additional areas unavailable to tower construction.</param>
/// <param name="ExistingTowerAnchors">Observed towers that may occupy otherwise unavailable sites.</param>
/// <param name="RequiredExitAnchors">Camp exits that must remain reachable.</param>
/// <param name="FixedLeftAnchor">An optional retained position on the left flank.</param>
/// <param name="FixedRightAnchor">An optional retained position on the right flank.</param>
/// <param name="AllowSingleTower">Whether single-tower candidates are returned after the pairs.</param>
/// <param name="PlanAhead">
/// Whether the sites are reserved for a camp that does not stand yet. The construction range of the camp layout's
/// buildings then replaces the game's current placement check, which demands standing buildings nearby and a site
/// free of the player's own units.
/// </param>
public sealed record DefenseTowerSiteRequest(
    int TowerDefinitionId,
    CampEntrance Entrance,
    IReadOnlyList<CampLayoutBuilding> CampLayout,
    IReadOnlyList<CampLayoutBuilding> Obstacles,
    IReadOnlyList<Rectangle> ReservedAreas,
    IReadOnlySet<Point> ExistingTowerAnchors,
    IReadOnlyList<Point> RequiredExitAnchors,
    Point? FixedLeftAnchor = null,
    Point? FixedRightAnchor = null,
    bool AllowSingleTower = false,
    bool PlanAhead = false);
