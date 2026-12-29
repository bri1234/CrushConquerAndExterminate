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

using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Supply;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Defense;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Opening;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Base;

/// <summary>
/// Owns the base layout and chooses construction sites.
/// </summary>
/// <remarks>
/// Where a building goes is a spatial question that the production queue does not answer. This manager plans
/// preferred tower sites, picks a concrete site for each building request, and clears own units from it.
/// <para>
/// The game needs the site together with the order, so the production manager, which runs first, asks for it
/// with <see cref="PrepareSite"/> while it gives the order (<see cref="CampSiteFinder"/>). A site given out is
/// reserved for the rest of the decision, because the construction site appears only once the order is carried
/// out.
/// </para>
/// </remarks>
public sealed class BaseManager : GameManager
{
    private const int MaximumClearanceTicks = 600;

    /// <summary>How long a building without a camp site waits at most before the next search: one minute.</summary>
    private const int FailedSearchTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>The rule name logged for a building placed beside its target instead of by the camp layout.</summary>
    private const string NearTargetRule = "NearTarget";

    /// <summary>The sites given out in the decision of <see cref="_reservationTick"/>.</summary>
    private readonly List<CampLayoutBuilding> _reserved = [];

    /// <summary>The building requests waiting for own units to leave their sites.</summary>
    private readonly Dictionary<Guid, PendingBuildingSite> _pendingSites = [];

    /// <summary>The buildings whose last camp site search found nothing, with what that search saw and its tick.</summary>
    /// <remarks>
    /// A request without a site is tried again in every decision. On MLTI_09 the camp standard's second repair bay of
    /// the Mechanoids found no site from minute 19 on, and its search took 19 ms in every decision for the rest of the
    /// match.
    /// </remarks>
    private readonly Dictionary<int, (ulong Obstacles, int Reserved, bool AllowOwnUnits, int Tick)> _failedSearches = [];

    /// <summary>Moves own units off construction sites without issuing duplicate orders each decision.</summary>
    private readonly BuildingSiteClearance _clearance = new();

    /// <summary>The preferred tower sites, in the order towers should take them.</summary>
    private CampLayoutBuilding[] _towerSites = [];

    /// <summary>Gets the planned entrance and cliff tower sites for camp defense.</summary>
    internal IReadOnlyList<TowerSite> PreferredTowerSites { get; private set; } = [];

    /// <summary>Gets units that later managers must not order back onto a pending construction site.</summary>
    internal IReadOnlySet<Guid> UnitsClearingBuildingSites => _clearance.ClearingUnitIds;

    /// <summary>The faction's camp buildings, resolved once.</summary>
    private CampBuildingSet? _camp;

    /// <summary>The decision tick the reserved sites belong to.</summary>
    private int _reservationTick = -1;

    /// <summary>Plans tower sites after the opening manager has chosen the camp site.</summary>
    /// <param name="context">The match preparation.</param>
    protected override void OnPrepare(PreparationContext context)
    {
        _camp = CampBuildingSet.Resolve(context.World.Faction);
        OpeningManager opening = context.Manager<OpeningManager>();
        if (opening.Site is not { } site || opening.Regions is not { } regions)
        {
            return;
        }

        PreferredTowerSites = SpreadOverEntrances(
            TowerSitePlan.Create(context.World, _camp, site, regions, _camp.LongRangeTowerDefinitionId));
        _towerSites = [.. PreferredTowerSites
            .Select(tower => new CampLayoutBuilding(_camp.LongRangeTowerDefinitionId, tower.Anchor))];
    }

    /// <summary>Orders the tower sites so that every entrance gets one tower before any gets a second.</summary>
    /// <param name="sites">The planned sites: the entrances by route from the headquarters, then the cliffs.</param>
    /// <returns>The flank of every entrance nearest to its passage, then the other sites in plan order.</returns>
    /// <remarks>
    /// The opening builds two towers. In plan order both would flank the nearest entrance while a farther one stays
    /// open, often the way the tankers take to a second oil source.
    /// </remarks>
    internal static IReadOnlyList<TowerSite> SpreadOverEntrances(IReadOnlyList<TowerSite> sites)
    {
        TowerSite[] first = [.. sites
            .Where(site => site.Entrance is not null)
            .GroupBy(site => site.Entrance!.Id)
            .Select(entrance => entrance.MinBy(site =>
                Vector2.DistanceSquared(site.Anchor.ToVector2(), site.Entrance!.Center.ToVector2()))!)];
        return [.. first, .. sites.Where(site => !first.Contains(site))];
    }

    /// <summary>Gets whether a new tower would take one of the planned tower sites now.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="towerDefinitionId">The tower to place.</param>
    /// <returns>Whether a tower site is free, rather than only some other spot of the camp.</returns>
    internal bool HasFreeTowerSite(DecisionContext context, int towerDefinitionId)
    {
        OpeningManager opening = context.Manager<OpeningManager>();
        _camp ??= CampBuildingSet.Resolve(context.World.Faction);
        return opening.Regions is { } regions &&
            CampSiteFinder.FindTowerSite(context.World, _camp, opening.Site, regions, _towerSites,
                towerDefinitionId) is not null;
    }

    /// <summary>Prepares a site, clearing own units from it before returning a buildable position.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="requestId">The production request whose site should remain stable.</param>
    /// <param name="definitionId">The building to construct.</param>
    /// <param name="siteTargetEntityId">
    /// The extractor or oil source to build near, or null for ordinary camp placement.
    /// </param>
    /// <returns>The position only when the game currently permits construction there.</returns>
    internal FixedVector2? PrepareSite(DecisionContext context, Guid requestId, int definitionId,
        Guid? siteTargetEntityId = null)
    {
        if (_reservationTick != context.CurrentTick)
        {
            _reserved.Clear();
            _reservationTick = context.CurrentTick;
        }

        _clearance.BeginDecision(context.CurrentTick);

        _camp ??= CampBuildingSet.Resolve(context.World.Faction);
        OpeningManager opening = context.Manager<OpeningManager>();
        IAiObservation? siteTarget = siteTargetEntityId is Guid targetId
            ? FindSiteTarget(context.World, targetId)
            : null;
        if (siteTargetEntityId is not null && siteTarget is null)
        {
            _pendingSites.Remove(requestId);
            return null;
        }

        if (_pendingSites.TryGetValue(requestId, out PendingBuildingSite? pending))
        {
            pending.LastSeenTick = context.CurrentTick;
            FixedVector2 pendingPosition = CampSiteFinder.GetPosition(definitionId, pending.Anchor);
            if (pending.DefinitionId == definitionId &&
                context.World.Spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(definitionId, pendingPosition) ==
                AiBuildingPlacementStatus.CanPlace)
            {
                if (context.World.Spatial.EvaluateBuildingPlacement(definitionId, pendingPosition) ==
                    AiBuildingPlacementStatus.CanPlace)
                {
                    _pendingSites.Remove(requestId);
                    _reserved.Add(new CampLayoutBuilding(definitionId, pending.Anchor));
                    RecordSite(context.World, requestId, definitionId, pending.Anchor, siteTarget,
                        "the cleared site is free now", pending.Rule);
                    return pendingPosition;
                }

                bool wasTimedOut = pending.TimedOut;
                pending.TimedOut |= context.CurrentTick - pending.StartedTick >= MaximumClearanceTicks;
                if (pending.TimedOut && !wasTimedOut)
                {
                    Record(context.World, "BuildingSiteTimedOut", "own units did not clear the site in time",
                        requestId, values: new Dictionary<string, object?>
                        {
                            ["definitionId"] = definitionId,
                            ["anchor"] = pending.Anchor,
                        });
                }

                if (!pending.TimedOut)
                {
                    _clearance.Clear(context.World, context.Commands, BuildingSiteChecker.GetBounds(definitionId, pending.Anchor));
                    return null;
                }
            }
            else
            {
                _pendingSites.Remove(requestId);
                pending = null;
            }
        }

        bool allowOwnUnits = pending?.TimedOut != true;
        CampLayoutBuilding[] reserved =
        [
            .. _reserved,
            .. _pendingSites.Where(entry => entry.Key != requestId)
                .Select(entry => new CampLayoutBuilding(entry.Value.DefinitionId, entry.Value.Anchor)),
        ];
        Point? nearby = siteTarget is null
            ? null
            : FindSiteNear(context.World, opening.Regions, definitionId, siteTarget, allowOwnUnits);

        // A target at an outpost gets the site next to the outpost's headquarters when nothing near the target is in
        // construction range, and never a site in the camp.
        AiStructureObservation? outpost = siteTarget is null
            ? null
            : context.Manager<SupplyManager>().FindOutpost(AiGeometry.GetTile(siteTarget.Position));
        if (nearby is null && outpost is not null)
        {
            nearby = FindSiteNear(context.World, opening.Regions, definitionId, outpost, allowOwnUnits);
            if (nearby is null)
            {
                return null;
            }
        }

        CampSiteChoice? campSite = nearby is null
            ? FindCampSite(context, opening, reserved, definitionId, allowOwnUnits)
            : null;
        if ((nearby ?? campSite?.Anchor) is not Point anchor)
        {
            return null;
        }

        string rule = campSite?.Rule.ToString() ?? NearTargetRule;
        FixedVector2 position = CampSiteFinder.GetPosition(definitionId, anchor);
        if (context.World.Spatial.EvaluateBuildingPlacement(definitionId, position) ==
            AiBuildingPlacementStatus.CanPlace)
        {
            _pendingSites.Remove(requestId);
            _reserved.Add(new CampLayoutBuilding(definitionId, anchor));
            RecordSite(context.World, requestId, definitionId, anchor, siteTarget, DescribeRule(rule), rule);
            return position;
        }

        Record(context.World, "ClearBuildingSite", "own units stand on the chosen site", requestId,
            siteTarget?.Id, new Dictionary<string, object?>
            {
                ["definitionId"] = definitionId,
                ["anchor"] = anchor,
                ["rule"] = rule,
            });
        _pendingSites[requestId] = new PendingBuildingSite(definitionId, anchor, rule, context.CurrentTick);
        _clearance.Clear(context.World, context.Commands, BuildingSiteChecker.GetBounds(definitionId, anchor));
        return null;
    }

    /// <summary>Searches a camp site, unless the last search for the building found none and nothing changed since.</summary>
    /// <remarks>
    /// The site depends on the known structures, which the route fingerprint covers, and on the sites reserved in the
    /// decision. Enemy units on a site are not covered, so a building without a site searches again after
    /// <see cref="FailedSearchTicks"/> even when nothing else changed.
    /// </remarks>
    /// <param name="context">The current decision.</param>
    /// <param name="opening">The opening manager with the camp site and regions.</param>
    /// <param name="reserved">The sites already given to other buildings.</param>
    /// <param name="definitionId">The building to construct.</param>
    /// <param name="allowOwnUnits">Whether own units on a site may be sent away.</param>
    /// <returns>The site, or null when none is found or the last search found none.</returns>
    private CampSiteChoice? FindCampSite(DecisionContext context, OpeningManager opening,
        IReadOnlyList<CampLayoutBuilding> reserved, int definitionId, bool allowOwnUnits)
    {
        ulong obstacles = context.World.Spatial.RouteFingerprint;
        if (_failedSearches.TryGetValue(definitionId, out var failed) && failed.Obstacles == obstacles &&
            failed.Reserved == reserved.Count && failed.AllowOwnUnits == allowOwnUnits &&
            context.CurrentTick - failed.Tick < FailedSearchTicks)
        {
            return null;
        }

        CampSiteChoice? site = CampSiteFinder.Find(context.World, _camp!, opening.Site, opening.Regions, _towerSites,
            reserved, definitionId, allowOwnUnits, requiresReachableDock: true);
        if (site is null)
        {
            _failedSearches[definitionId] = (obstacles, reserved.Count, allowOwnUnits, context.CurrentTick);
        }
        else
        {
            _failedSearches.Remove(definitionId);
        }

        return site;
    }

    /// <summary>Finds the operational own structure or the oil source a building belongs next to.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="id">The identifier of the structure or source.</param>
    /// <returns>The target, or null when it is gone.</returns>
    /// <remarks>
    /// A power station is ordered for the source a mobile extractor drives to, so that it stands when the extractor
    /// arrives. Every source is known from the map, also one in the fog.
    /// </remarks>
    private static IAiObservation? FindSiteTarget(AiWorldView world, Guid id)
    {
        AiStructureObservation? structure = world.OwnStructureObservations.FirstOrDefault(structure =>
            structure.Id == id && structure.State == StructureState.Operational);
        if (structure is not null)
        {
            return structure;
        }

        return PlacementMapSnapshot.Create(world, ignoreFogOfWar: true).OilPatches
            .FirstOrDefault(patch => patch.Id == id);
    }

    /// <summary>Finds the free site nearest to a target that keeps clear of every planned tower site.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="regions">The terrain regions, or null when no camp was planned and no tower site exists.</param>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="target">The structure or oil source the building belongs next to.</param>
    /// <param name="allowOwnUnits">Whether own mobile units may be moved away before building.</param>
    /// <returns>The anchor, or null when no site is free.</returns>
    /// <remarks>
    /// The power station of a new oil extractor would otherwise take the tower site of a nearby entrance, which is
    /// often the one its tankers pass, or stand where its dock cannot be reached.
    /// </remarks>
    private Point? FindSiteNear(AiWorldView world, RegionMap? regions, int definitionId,
        IAiObservation target, bool allowOwnUnits)
    {
        int spacing = HeadquartersSiteOptions.Default.BuildingSpacingInTiles;
        BuildingSiteChecker? sites = regions is null
            ? null
            : new BuildingSiteChecker(world.Spatial, regions, spacing, 0);
        FixedVector2? position = AiBuildingPlacement.FindFreePosition(world.Spatial, definitionId, target.Position,
            allowOwnUnits, candidate =>
                (sites is null || KeepsTowerSitesFree(sites, definitionId, AiGeometry.GetTile(candidate))) &&
                CanTankersDock(world, definitionId, AiGeometry.GetTile(candidate), target));
        return position is { } found ? AiGeometry.GetTile(found) : null;
    }

    /// <summary>Gets whether tankers can drive from the target extractor's dock to a power station's dock.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="anchor">The building's anchor tile.</param>
    /// <param name="target">The extractor, or the oil source an extractor will stand on.</param>
    /// <returns>Whether no tanker dock is involved or no blocked route between both docks is known.</returns>
    /// <remarks>
    /// A station whose dock lies on impassable ground is useless: on MLTI_03 the game dropped every tanker sent to
    /// such a station at once, while its route's tankers kept driving to a station ten times as far away.
    /// </remarks>
    private bool CanTankersDock(AiWorldView world, int definitionId, Point anchor, IAiObservation target)
    {
        _camp ??= CampBuildingSet.Resolve(world.Faction);
        int targetDefinitionId = target is AiStructureObservation structure
            ? structure.DefinitionId
            : _camp.OilExtractorDefinitionId;
        if (!AiDocking.TryGetApproachTile(definitionId, anchor, out Point dock) ||
            !AiDocking.TryGetApproachTile(targetDefinitionId, AiGeometry.GetTile(target.Position), out Point start))
        {
            return true;
        }

        return world.Spatial.FindPathCost(_camp.TankerDefinitionId, start, dock).Status !=
            AiSpatialQueryStatus.Unreachable;
    }

    /// <summary>Gets whether a building keeps the spacing to every planned tower site.</summary>
    /// <param name="sites">The site checker with the camp's building spacing.</param>
    /// <param name="definitionId">The building.</param>
    /// <param name="anchor">The building's anchor tile.</param>
    /// <returns>Whether no tower site lies too close.</returns>
    private bool KeepsTowerSitesFree(BuildingSiteChecker sites, int definitionId, Point anchor)
    {
        BuildingArea area = BuildingSiteChecker.GetArea(definitionId, anchor);
        return _towerSites.All(tower =>
            !sites.AreTooClose(area, BuildingSiteChecker.GetArea(tower.BuildingDefinitionId, tower.Anchor)));
    }

    /// <summary>Explains a building site handed to the production manager.</summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="requestId">The production request that needs the site.</param>
    /// <param name="definitionId">The building to place.</param>
    /// <param name="anchor">The chosen anchor tile.</param>
    /// <param name="siteTarget">The structure or oil source the building belongs next to, if any.</param>
    /// <param name="reason">Why this site was chosen.</param>
    /// <param name="rule">The placement rule that chose the site, see <see cref="DescribeRule"/>.</param>
    private void RecordSite(AiWorldView world, Guid requestId, int definitionId, Point anchor,
        IAiObservation? siteTarget, string reason, string rule)
    {
        Record(world, "SelectBuildingSite", reason, requestId, siteTarget?.Id, new Dictionary<string, object?>
        {
            ["definitionId"] = definitionId,
            ["anchor"] = anchor,
            ["rule"] = rule,
            ["target"] = siteTarget is null ? null : AiGeometry.GetTile(siteTarget.Position),
            ["distanceToTarget"] = siteTarget is null
                ? null
                : Math.Round(Vector2.Distance(anchor.ToVector2(), AiGeometry.GetTile(siteTarget.Position).ToVector2()), 1),
        });
    }

    /// <summary>Explains a placement rule in the decision log, so that a fallback stands out.</summary>
    /// <param name="rule">The name of a <see cref="CampSiteRule"/>, or <see cref="NearTargetRule"/>.</param>
    /// <returns>The reason of the site selection.</returns>
    private static string DescribeRule(string rule) => rule switch
    {
        NearTargetRule => "nearest free site to the target",
        nameof(CampSiteRule.PlannedAnchor) => "planned anchor of the camp layout",
        nameof(CampSiteRule.TowerSite) => "planned tower site",
        nameof(CampSiteRule.CampSearch) => "best free site of the camp layout",
        nameof(CampSiteRule.RelaxedSearch) => "fallback: spaced site of the camp region near a chokepoint",
        _ => "fallback: nearest permitted position, ignoring the camp layout",
    };

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries)
    {
        foreach ((Guid requestId, PendingBuildingSite pending) in _pendingSites)
        {
            entries.Add(State("PendingBuildingSite", new Dictionary<string, object?>
            {
                ["requestId"] = requestId,
                ["definitionId"] = pending.DefinitionId,
                ["anchor"] = pending.Anchor,
                ["rule"] = pending.Rule,
                ["startedTick"] = pending.StartedTick,
                ["timedOut"] = pending.TimedOut,
            }));
        }

        foreach (TowerSite tower in PreferredTowerSites)
        {
            entries.Add(State("PreferredTowerSite", new Dictionary<string, object?> { ["anchor"] = tower.Anchor }));
        }
    }

    /// <summary>Forgets sites whose production requests were not considered in this decision.</summary>
    /// <param name="context">The current decision.</param>
    protected override void OnDecide(DecisionContext context)
    {
        _clearance.BeginDecision(context.CurrentTick);
        foreach (Guid requestId in _pendingSites
            .Where(entry => entry.Value.LastSeenTick != context.CurrentTick)
            .Select(entry => entry.Key).ToArray())
        {
            _pendingSites.Remove(requestId);
        }

        _clearance.PruneOrders();
    }
}
